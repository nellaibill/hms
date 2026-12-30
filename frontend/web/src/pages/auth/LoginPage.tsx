import { useState, type FormEvent } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { ApiError, NetworkError, type SignInRoleResponse } from '@hms/shared';
import { consumeSessionExpiredFlag } from '@/lib/sessionExpiry';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { PasswordInput } from '@/components/ui/password-input';
import { Label } from '@/components/ui/label';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { HospitalLogo } from '@/components/shell/HospitalLogo';
import { ThemeToggle } from '@/components/shell/ThemeToggle';
import { branding } from '@/config/branding';
import { useAuth } from '@/features/auth/AuthContext';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { authApi } from '@/services/apiClient';

interface LocationState {
  from?: string;
}

// Remembers the last hospital code someone actually signed in with on this browser, so a
// desk that signs in to another hospital keeps getting that one. A browser that has never
// signed in starts with 'lhs', Lakshmi Hospitals' code — the hospital this system is
// installed for. It's only the box's starting text: whatever code is typed is what's used.
const LAST_HOSPITAL_CODE_KEY = 'hms.lastHospitalCode';
const DEFAULT_HOSPITAL_CODE = 'lhs';

function readLastHospitalCode(): string {
  try {
    return localStorage.getItem(LAST_HOSPITAL_CODE_KEY) || DEFAULT_HOSPITAL_CODE;
  } catch {
    return DEFAULT_HOSPITAL_CODE;
  }
}

/** "Sign in as" starts on the Super Admin role, as the old fixed list did, or else the first role. */
function defaultRole(roles: SignInRoleResponse[]): SignInRoleResponse | undefined {
  return roles.find((role) => role.name.trim().toLowerCase() === 'super admin') ?? roles[0];
}

function rolesLoadErrorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof NetworkError) return 'Can’t reach the HMS server to load the roles.';
  return 'Couldn’t load the roles. Check the hospital code.';
}

export default function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const { data: brandingConfig } = useBrandingQuery();
  const appTitle = brandingConfig?.appTitle ?? branding.systemName;

  const [hospitalCode, setHospitalCode] = useState(readLastHospitalCode);
  const [roleId, setRoleId] = useState('');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  // Lazy initializer — reads (and clears) the flag the global 401 handler sets exactly once,
  // so a forced logout from an expired session shows an explanation here instead of a bare
  // sign-in form with no context for why the user was suddenly signed out.
  const [error, setError] = useState<string | null>(() =>
    consumeSessionExpiredFlag('hospital') ? 'Your session has expired. Please sign in again.' : null,
  );
  const [isSubmitting, setIsSubmitting] = useState(false);

  // ADR-213: "Sign in as" lists the hospital's own active roles (Roles Management), loaded
  // for the hospital code as it's typed. The chosen role's id is what sign-in sends.
  const trimmedCode = hospitalCode.trim();
  const rolesCode = useDebouncedValue(trimmedCode, 400);
  const rolesQuery = useQuery({
    queryKey: ['auth', 'sign-in-roles', rolesCode.toLowerCase()],
    queryFn: ({ signal }) => authApi.getSignInRoles(rolesCode, signal),
    enabled: rolesCode.length > 0,
    staleTime: 60_000,
    retry: false,
  });
  // Roles only count once they're for the code in the box, not one still being typed over.
  const roles = rolesCode === trimmedCode ? (rolesQuery.data ?? []) : [];
  const selectedRole = roles.find((role) => role.id === roleId) ?? defaultRole(roles);
  const isLoadingRoles = trimmedCode.length > 0 && (rolesCode !== trimmedCode || rolesQuery.isLoading);

  let roleHint: { text: string; isError: boolean } | null = null;
  if (!trimmedCode) roleHint = { text: 'Enter your hospital code to see its roles.', isError: false };
  else if (isLoadingRoles) roleHint = { text: 'Loading roles…', isError: false };
  else if (rolesQuery.isError) roleHint = { text: rolesLoadErrorMessage(rolesQuery.error), isError: true };
  else if (roles.length === 0) roleHint = { text: 'This hospital has no active roles. Ask your hospital administrator.', isError: true };
  else if (selectedRole?.description) roleHint = { text: selectedRole.description, isError: false };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    if (!trimmedCode || !username.trim() || !password.trim()) {
      setError('Enter your hospital code, username, and password to continue.');
      return;
    }
    if (!selectedRole) {
      setError(isLoadingRoles ? 'Wait a moment for the roles to load, then sign in.' : 'Choose who you are signing in as.');
      return;
    }

    setError(null);
    setIsSubmitting(true);
    try {
      await login(trimmedCode, selectedRole.id, username.trim(), password);
      try {
        localStorage.setItem(LAST_HOSPITAL_CODE_KEY, trimmedCode);
      } catch {
        // Best-effort convenience only — a blocked/full localStorage shouldn't fail a
        // successful login.
      }
      const from = (location.state as LocationState | null)?.from ?? '/dashboard';
      navigate(from, { replace: true });
    } catch (err) {
      // The API words every refusal for the person at the desk (wrong details, a locked or
      // deactivated account, the wrong "Sign in as"), so its message is shown as-is.
      if (err instanceof ApiError) setError(err.message);
      else if (err instanceof NetworkError)
        setError('Can’t reach the HMS server. Check this computer’s network connection; if it keeps happening, ask IT to check that the server is running.');
      else setError('Unable to sign in. Please try again.');
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-muted/30 px-4">
      {/* Soft brand-tinted backdrop — derives from --primary, so it re-tints automatically on a brand/color change. */}
      <div
        aria-hidden
        className="pointer-events-none absolute inset-0"
        style={{
          background:
            'radial-gradient(60% 50% at 50% 0%, hsl(var(--primary) / 0.10), transparent), radial-gradient(40% 35% at 100% 100%, hsl(var(--primary) / 0.06), transparent)',
        }}
      />

      <div className="absolute right-4 top-4">
        <ThemeToggle />
      </div>

      <Card className="relative w-full max-w-md shadow-soft-lg">
        <CardHeader className="items-center text-center">
          {/* showName=false — the app title is already shown once below as the CardDescription;
              showing it a second time next to the logo also skewed this row off-center
              (a wide fixed-width logo image + separate text block don't read as one
              centered unit the way the logo alone does). */}
          <HospitalLogo slot="login" className="mb-2" showName={false} imageClassName="max-h-24 max-w-80" />
          <CardTitle className="mt-2">Sign in</CardTitle>
          <CardDescription>{appTitle}</CardDescription>
        </CardHeader>
        <CardContent>
          <form className="flex flex-col gap-4" onSubmit={handleSubmit} noValidate>
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="hospitalCode">Hospital code</Label>
              <Input
                id="hospitalCode"
                autoComplete="organization"
                placeholder="e.g. cauvery"
                value={hospitalCode}
                onChange={(event) => setHospitalCode(event.target.value)}
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="role">Sign in as</Label>
              {/* Ignores the empty value the Select reports when its options go away while the
                  code is retyped, so the role chosen comes back with the roles. */}
              <Select
                value={selectedRole?.id ?? ''}
                onValueChange={(value) => value && setRoleId(value)}
                disabled={roles.length === 0}
              >
                <SelectTrigger id="role">
                  <SelectValue placeholder={isLoadingRoles ? 'Loading roles…' : 'Select your role'} />
                </SelectTrigger>
                <SelectContent>
                  {roles.map((role) => (
                    <SelectItem key={role.id} value={role.id}>
                      {role.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {roleHint && (
                <p className={roleHint.isError ? 'text-xs text-destructive' : 'text-xs text-muted-foreground'}>{roleHint.text}</p>
              )}
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="username">Username</Label>
              <Input
                id="username"
                autoComplete="username"
                placeholder="e.g. dr.karthikeyan"
                value={username}
                onChange={(event) => setUsername(event.target.value)}
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="password">Password</Label>
              <PasswordInput
                id="password"
                autoComplete="current-password"
                placeholder="••••••••"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
              />
            </div>

            {error && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {error}
              </p>
            )}

            <Button type="submit" size="lg" className="mt-1" disabled={isSubmitting}>
              {isSubmitting ? 'Signing in…' : 'Sign in'}
            </Button>
          </form>
        </CardContent>
      </Card>
    </div>
  );
}
