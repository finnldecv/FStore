import axios from 'axios';

/**
 * The access token lives here, in module memory, and nowhere else: never in localStorage or sessionStorage.
 * The refresh token is an httpOnly cookie that JavaScript cannot read.
 * This file imports axios directly (not the shared client) so the refresh call can't trigger the 401 interceptor.
 */

const baseURL = import.meta.env.VITE_API_BASE_URL;

export const AUTH_PATH = '/identity/api/auth';

type Listener = () => void;

let accessToken: string | null = null;
const listeners = new Set<Listener>();

export const getAccessToken = () => accessToken;

export const setAccessToken = (token: string | null) => {
  if (token === accessToken) return;
  accessToken = token;
  listeners.forEach((listener) => listener());
};

export const subscribeToSession = (listener: Listener) => {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
};

let refreshInFlight: Promise<string | null> | null = null;

/**
 * Exchanges the refresh cookie for a new access token. Resolves with the token, or null when the session is gone.
 * Concurrent callers share one request, so a burst of 401s (or React StrictMode's double mount) causes one refresh.
 */
export const refreshSession = (): Promise<string | null> => {
  if (!refreshInFlight) {
    refreshInFlight = axios
      .post<{ accessToken: string }>(`${baseURL}${AUTH_PATH}/refresh`, null, { withCredentials: true })
      .then(({ data }) => {
        setAccessToken(data.accessToken);
        return data.accessToken;
      })
      .catch(() => {
        setAccessToken(null);
        return null;
      })
      .finally(() => {
        refreshInFlight = null;
      });
  }
  return refreshInFlight;
};

/** Revokes the session on the server. The local state is cleared even if the request fails. */
export const endSession = async () => {
  try {
    await axios.post(`${baseURL}${AUTH_PATH}/logout`, null, { withCredentials: true });
  } catch {
    // The cookie may already be gone or the server unreachable. The user is logged out locally either way.
  } finally {
    setAccessToken(null);
  }
};
