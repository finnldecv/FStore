import axios from 'axios';
import type { InternalAxiosRequestConfig } from 'axios';
import { API_BASE_URL } from './config';
import { AUTH_PATH, getAccessToken, refreshSession } from './session';

export const http = axios.create({
  baseURL: API_BASE_URL,
  headers: { 'Content-Type': 'application/json' },
  // The refresh cookie is only sent to the identity auth path, but the browser must be allowed to send it.
  withCredentials: true,
});

type RetriableConfig = InternalAxiosRequestConfig & { _retried?: boolean };

http.interceptors.request.use((config) => {
  const token = getAccessToken();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

const isAuthEndpoint = (url?: string) => !!url && url.includes(AUTH_PATH);

http.interceptors.response.use(
  (response) => response,
  async (error) => {
    const config: RetriableConfig | undefined = error.config;

    // A 401 from login/register/refresh/logout is a real answer, not an expired token.
    if (error.response?.status === 401 && config && !config._retried && !isAuthEndpoint(config.url)) {
      config._retried = true;

      // refreshSession() shares one request between all callers, so parallel 401s trigger exactly one refresh.
      const token = await refreshSession();
      if (token) {
        config.headers.Authorization = `Bearer ${token}`;
        return http(config);
      }

      window.location.href = '/login';
      return Promise.reject(error);
    }

    if (error.response?.status === 401 || error.response?.status === 404) {
      return Promise.reject(error);
    }

    const message =
      error.response?.data?.error ||
      error.response?.data?.title ||
      error.message ||
      'Something went wrong';

    console.error('[API Error]', {
      url: error.config?.url,
      method: error.config?.method,
      status: error.response?.status,
      message,
    });

    return Promise.reject(error);
  }
);
