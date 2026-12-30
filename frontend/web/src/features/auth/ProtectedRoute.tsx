import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from './AuthContext';

/** ADR-214: off — a user carries on with the password the Super Admin set for them, and isn't
 * sent to Change Password at their first sign-in. The server still marks such accounts
 * (User.MustChangePassword) and the /change-password page still works; set this back to true
 * to make those users change their password before anything else again. */
const FORCE_PASSWORD_CHANGE_AT_FIRST_SIGN_IN = false;

export function ProtectedRoute() {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();

  if (!isAuthenticated) {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />;
  }

  // Someone else chose this user's current password (admin reset, or the initial password
  // set during hospital registration) — block every other route until they rotate it away
  // from what that other person knows. See User.MustChangePassword's own doc comment.
  if (FORCE_PASSWORD_CHANGE_AT_FIRST_SIGN_IN && user?.mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />;
  }

  return <Outlet />;
}
