import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from '../features/auth/AuthContext';

const Loading = () => (
  <div className="d-flex justify-content-center py-5" role="status" aria-live="polite">
    <div className="spinner-border text-primary" aria-hidden="true"></div>
    <span className="visually-hidden">Loading…</span>
  </div>
);

/**
 * UX guard only: the gateway and the services still enforce auth.
 * While the silent refresh on load is running it shows a spinner and never redirects.
 */
export const ProtectedRoute = () => {
  const { userId, isLoading } = useAuth();
  const location = useLocation();

  if (isLoading) return <Loading />;
  if (!userId) return <Navigate to="/login" state={{ from: location }} replace />;
  return <Outlet />;
};

/** Needs the Vendor or the Admin role (product management). Same redirects as `AdminRoute`. */
export const VendorRoute = () => {
  const { userId, isAdmin, isVendor, isLoading } = useAuth();
  const location = useLocation();

  if (isLoading) return <Loading />;
  if (!userId) return <Navigate to="/login" state={{ from: location }} replace />;
  if (!isAdmin && !isVendor) return <Navigate to="/" replace />;
  return <Outlet />;
};

/** Needs the Admin role. A signed-out visitor goes to /login, a signed-in non-admin goes home. */
export const AdminRoute = () => {
  const { userId, isAdmin, isLoading } = useAuth();
  const location = useLocation();

  if (isLoading) return <Loading />;
  if (!userId) return <Navigate to="/login" state={{ from: location }} replace />;
  if (!isAdmin) return <Navigate to="/" replace />;
  return <Outlet />;
};
