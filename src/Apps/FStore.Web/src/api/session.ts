import axios from 'axios';
import { API_BASE_URL } from './config';

/**
 * The access token lives here, in module memory, and nowhere else: never in localStorage or sessionStorage.
 * The refresh token is an httpOnly cookie that JavaScript cannot read.
 * This file imports axios directly (not the shared client) so the refresh call can't trigger the 401 interceptor.
 */

const baseURL = API_BASE_URL;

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
let sessionGeneration = 0;

/**
 * Exchanges the refresh cookie for a new access token. Resolves with the token, or null when the session is gone.
 * Concurrent callers share one request, so a burst of 401s (or React StrictMode's double mount) causes one refresh.
 */
export const refreshSession = (): Promise<string | null> => {
  if (!refreshInFlight) {
    const generation = sessionGeneration;
    const request = axios
      .post<{ accessToken: string }>(`${baseURL}${AUTH_PATH}/refresh`, null, { withCredentials: true })
      .then(({ data }) => {
        if (generation !== sessionGeneration) return null;
        setAccessToken(data.accessToken);
        return data.accessToken;
      })
      .catch((error: unknown) => {
        if (generation !== sessionGeneration) return null;
        if (axios.isAxiosError(error) && error.response?.status === 401) {
          setAccessToken(null);
          return null;
        }
        throw error;
      })
      .finally(() => {
        if (refreshInFlight === request) refreshInFlight = null;
      });
    refreshInFlight = request;
  }
  return refreshInFlight;
};

/** Revokes the session on the server. The local state is cleared even if the request fails. */
export const endSession = async () => {
  sessionGeneration++;
  refreshInFlight = null;
  setAccessToken(null);
  try {
    await axios.post(`${baseURL}${AUTH_PATH}/logout`, null, { withCredentials: true });
  } catch {
    // The cookie may already be gone or the server unreachable. The user is logged out locally either way.
  }
};
