import { createContext, useCallback, useContext, useEffect, useState, useSyncExternalStore } from 'react';
import type { ReactNode } from 'react';
import { jwtDecode } from 'jwt-decode';
import { endSession, getAccessToken, refreshSession, setAccessToken, subscribeToSession } from '../../api/session';

interface JwtPayload {
  sub: string;
  email: string;
  name: string;
  exp: number;
  role?: string | string[];
  'http://schemas.microsoft.com/ws/2008/06/identity/claims/role'?: string | string[];
}

interface AuthContextType {
  token: string | null;
  userId: string | null;
  email: string | null;
  isAdmin: boolean;
  /** True until the silent refresh on page load has finished. */
  isLoading: boolean;
  login: (token: string) => void;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

interface AuthProviderProps {
  children: ReactNode;
  /** Set to false in tests to skip the silent refresh on mount. */
  restoreSession?: boolean;
}

export const AuthProvider = ({ children, restoreSession = true }: AuthProviderProps) => {
  // The token is held in memory by api/session.ts. It is gone on reload and recovered through the refresh cookie.
  const token = useSyncExternalStore(subscribeToSession, getAccessToken);
  const [isLoading, setIsLoading] = useState(restoreSession);

  useEffect(() => {
    if (!restoreSession) return;
    let active = true;
    refreshSession()
      .catch((error: unknown) => {
        console.error('[Session Restore Error]', error);
      })
      .finally(() => {
        if (active) setIsLoading(false);
      });
    return () => {
      active = false;
    };
  }, [restoreSession]);

  let userId: string | null = null;
  let email: string | null = null;
  let isAdmin = false;

  if (token) {
    try {
      const decoded = jwtDecode<JwtPayload>(token);
      userId = decoded.sub;
      email = decoded.email;

      const rolesClaim = decoded.role || decoded['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'];

      if (rolesClaim) {
        const rolesArray = Array.isArray(rolesClaim) ? rolesClaim : [rolesClaim];
        isAdmin = rolesArray.includes('Admin');
      }
    } catch {
      // If token is malformed, these remain null
    }
  }

  const login = useCallback((newToken: string) => setAccessToken(newToken), []);
  const logout = useCallback(() => endSession(), []);

  if (isLoading) {
    return (
      <div className="d-flex justify-content-center align-items-center vh-100" role="status" aria-live="polite">
        <div className="spinner-border text-primary" aria-hidden="true"></div>
        <span className="visually-hidden">Loading…</span>
      </div>
    );
  }

  return (
    <AuthContext.Provider value={{ token, userId, email, isAdmin, isLoading, login, logout }}>
      {children}
    </AuthContext.Provider>
  );
};

// eslint-disable-next-line react-refresh/only-export-components
export const useAuth = () => {
  const context = useContext(AuthContext);
  if (!context) throw new Error('useAuth must be used within AuthProvider');
  return context;
};
