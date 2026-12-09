import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { LoginResponse } from '@hms/shared';
import { brandingQueryKey } from '../branding/hooks/useBrandingQuery';
import { authApi, setAuthToken, setUnauthorizedHandler } from '../../services/apiClient';
import { markSessionExpired } from '../../lib/sessionExpiry';
import { isConsultantRoleName } from '../../lib/isConsultantRoleName';
import { effectivePermissionKeys } from './billingPermissions';
import type { AuthUser, Role } from './types';

const STORAGE_KEY = 'hms-session';

/** No expiry (ADR-131): the session lasts until logout, closing the tab (sessionStorage), or
 * a 401 from the API. A session saved by an older build may still carry an `expiresAt`; it's
 * ignored, and if its token has expired the first request's 401 signs the user out. */
interface StoredSession {
  token: string;
  user: AuthUser;
}

interface AuthContextValue {
  user: AuthUser | null;
  isAuthenticated: boolean;
  /** `roleId` is the role chosen under "Sign in as" — one of the hospital's active roles (ADR-213). */
  login: (hospitalCode: string, roleId: string, username: string, password: string) => Promise<void>;
  logout: () => void;
  /** UI-only hint mirroring the backend's [RequirePermission(key)] checks — hides/disables
   * actions the user's role doesn't have, so they don't fill in a form only to hit a 403. */
  hasPermission: (key: string) => boolean;
  /** UI-only hint mirroring the backend's [RequireFeature(key)] checks — hides/disables
   * nav/actions for a module the tenant doesn't have. See AuthUser.featureKeys's own doc
   * comment for why the backend never trusts this snapshot for enforcement. */
  hasFeature: (key: string) => boolean;
  /** Called after a successful change-password submission — clears the forced-change flag
   * on the in-memory and stored session without a full re-login. */
  clearMustChangePassword: () => void;
  /** Non-null only when this user's Role is Consultant/Doctor AND they're linked to a
   * consultant record — mirrors the backend's ClaimsPrincipalExtensions.GetScopedConsultantId
   * exactly, so a Super Admin/Admin who happens to also be linked isn't restricted. Clinical
   * list screens (OPD, Admissions, etc.) use this to lock their Department/Consultant filters
   * to this user's own consultant. UI convenience only — the backend enforces the real
   * restriction regardless of what this value is. */
  scopedConsultantId: string | null;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

function readStoredSession(): StoredSession | null {
  const raw = sessionStorage.getItem(STORAGE_KEY);
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as StoredSession;
    if (!parsed.token || !parsed.user) {
      sessionStorage.removeItem(STORAGE_KEY);
      return null;
    }
    return parsed;
  } catch {
    return null;
  }
}

function toAuthUser(response: LoginResponse): AuthUser {
  const { user } = response;
  return {
    id: user.id,
    name: `${user.firstName} ${user.lastName}`.trim(),
    role: user.loginType as Role,
    username: user.username,
    email: user.email,
    roleName: user.roleName,
    permissionKeys: user.permissionKeys,
    featureKeys: user.featureKeys,
    hiddenMenus: user.hiddenMenus ?? [],
    permissionsVersion: user.permissionsVersion,
    mustChangePassword: user.mustChangePassword,
    consultantId: user.consultantId,
  };
}

function sameKeys(a: readonly string[], b: readonly string[]): boolean {
  if (a.length !== b.length) return false;
  const set = new Set(a);
  return b.every((key) => set.has(key));
}

// Initializes the module-level HTTP token holder synchronously (outside React state) so
// the very first render's queries carry a restored token, not just renders after an effect.
const initialSession = readStoredSession();
setAuthToken(initialSession?.token ?? null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(initialSession?.user ?? null);
  const queryClient = useQueryClient();

  const login = async (hospitalCode: string, roleId: string, username: string, password: string) => {
    const response = await authApi.login(hospitalCode, { roleId, username, password });
    const session: StoredSession = { token: response.token, user: toAuthUser(response) };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    setAuthToken(session.token);
    setUser(session.user);
    // Branding is now tenant-scoped server-side (see ADR referenced in BrandingModule.cs) —
    // any cached response from a *different* hospital's session in this same browser tab
    // (or the anonymous pre-login fallback) must be thrown away so ThemeProvider re-fetches
    // this hospital's own branding, not whatever was cached under the shared queryKey.
    void queryClient.invalidateQueries({ queryKey: brandingQueryKey });
  };

  const logout = () => {
    sessionStorage.removeItem(STORAGE_KEY);
    setAuthToken(null);
    setUser(null);
    void queryClient.invalidateQueries({ queryKey: brandingQueryKey });
  };

  // Lets the shared HttpClient force a logout the moment any request comes back 401 (an
  // expired or otherwise invalid token) instead of leaving every subsequent request on the
  // page fail silently. Refs (rather than listing `user`/`logout` as effect deps) avoid
  // re-registering the handler on every render while still always calling the latest
  // versions. Guarded on `userRef.current` — GET /branding is deliberately called with no
  // token at all on the pre-login screen and always 401s there by design (see
  // useBrandingQuery's own doc comment), which must never be mistaken for a real session
  // expiring.
  const userRef = useRef(user);
  userRef.current = user;
  const logoutRef = useRef(logout);
  logoutRef.current = logout;
  useEffect(() => {
    setUnauthorizedHandler(() => {
      if (!userRef.current) return;
      markSessionExpired('hospital');
      logoutRef.current();
    });
    return () => setUnauthorizedHandler(null);
  }, []);

  // ADR-145: the hospital's features are re-read from the API — on window focus and every minute
  // — rather than trusted from the login, so a feature (or one part of it, e.g. HR's Leave
  // Requests) a Platform Admin switches off disappears from menus, cards and pages without a
  // re-login. The backend's [RequireFeature] checks stay the real boundary either way.
  const liveFeatures = useQuery({
    queryKey: ['auth', 'features', user?.id],
    queryFn: () => authApi.getFeatures(),
    enabled: user !== null,
    staleTime: 30_000,
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  });
  useEffect(() => {
    const live = liveFeatures.data;
    if (!live) return;
    setUser((current) => {
      if (!current || sameKeys(current.featureKeys, live)) return current;
      const updated = { ...current, featureKeys: live };
      const stored = readStoredSession();
      if (stored) {
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ ...stored, user: updated }));
      }
      return updated;
    });
  }, [liveFeatures.data]);

  // ADR-232: a Super Admin always holds Billing's detail keys, and a session from before they
  // existed holds what its old keys allowed — the same reading the API makes.
  const permissionKeys = useMemo(() => (user ? effectivePermissionKeys(user) : new Set<string>()), [user]);
  const hasPermission = (key: string) => permissionKeys.has(key);
  const hasFeature = (key: string) => user?.featureKeys.includes(key) ?? false;

  const clearMustChangePassword = () => {
    setUser((current) => {
      if (!current) return current;
      const updated = { ...current, mustChangePassword: false };
      const stored = readStoredSession();
      if (stored) {
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ ...stored, user: updated }));
      }
      return updated;
    });
  };

  const scopedConsultantId =
    user?.consultantId && isConsultantRoleName(user.roleName) ? user.consultantId : null;

  const value = useMemo(
    () => ({ user, isAuthenticated: user !== null, login, logout, hasPermission, hasFeature, clearMustChangePassword, scopedConsultantId }),
    [user, permissionKeys, scopedConsultantId],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within an AuthProvider');
  return ctx;
}
