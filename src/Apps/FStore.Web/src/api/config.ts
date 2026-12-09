declare global {
  interface Window {
    __APP_CONFIG__?: { apiOrigin?: string };
  }
}

const DEFAULT_API_BASE_URL = 'http://localhost:5000';

/**
 * The one place the API base URL is decided. Order: runtime `config.js` (nginx, from API_ORIGIN),
 * then the build-time VITE_API_BASE_URL, then localhost.
 */
export const resolveApiBaseUrl = (
  runtime: string | undefined = window.__APP_CONFIG__?.apiOrigin,
  buildTime: string | undefined = import.meta.env.VITE_API_BASE_URL,
): string => runtime?.trim() || buildTime?.trim() || DEFAULT_API_BASE_URL;

export const API_BASE_URL = resolveApiBaseUrl();
