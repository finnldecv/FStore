import { describe, it, expect, beforeEach, vi } from 'vitest';
import axios from 'axios';
import type { AxiosAdapter, InternalAxiosRequestConfig } from 'axios';
import { http } from './client';
import { endSession, getAccessToken, setAccessToken } from './session';

type Handler = (config: InternalAxiosRequestConfig) => { status: number; data?: unknown };

const useBackend = (handler: Handler) => {
  const calls: InternalAxiosRequestConfig[] = [];
  const adapter: AxiosAdapter = async (config) => {
    calls.push(config);
    const { status, data = {} } = handler(config);
    const response = { data, status, statusText: '', headers: {}, config };
    if (status >= 400) {
      throw Object.assign(new Error(`HTTP ${status}`), { isAxiosError: true, config, response });
    }
    return response;
  };
  http.defaults.adapter = adapter;
  return calls;
};

const tokenOf = (config: InternalAxiosRequestConfig) => String(config.headers.Authorization ?? '');

describe('http client session handling', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    setAccessToken('old-token');
    localStorage.clear();
    sessionStorage.clear();
  });

  it('sends the in-memory access token as a bearer token', async () => {
    const calls = useBackend(() => ({ status: 200 }));

    await http.get('/basket/api/basket');

    expect(tokenOf(calls[0])).toBe('Bearer old-token');
  });

  it('never writes the token to web storage', async () => {
    useBackend(() => ({ status: 200 }));
    const setItem = vi.spyOn(Storage.prototype, 'setItem');

    setAccessToken('another-token');
    await http.get('/basket/api/basket');

    expect(setItem).not.toHaveBeenCalled();
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it('two parallel 401s trigger exactly one refresh and both requests are retried once', async () => {
    const refresh = vi.spyOn(axios, 'post').mockResolvedValue({ data: { accessToken: 'new-token' } });
    const calls = useBackend((config) => ({ status: tokenOf(config) === 'Bearer new-token' ? 200 : 401 }));

    const [a, b] = await Promise.all([http.get('/basket/api/basket'), http.get('/order/api/orders/mine')]);

    expect(a.status).toBe(200);
    expect(b.status).toBe(200);
    expect(refresh).toHaveBeenCalledTimes(1);
    expect(refresh.mock.calls[0][0]).toContain('/identity/api/auth/refresh');
    expect(refresh.mock.calls[0][2]).toMatchObject({ withCredentials: true });
    expect(calls).toHaveLength(4);
    expect(getAccessToken()).toBe('new-token');
  });

  it('a 401 refresh clears the session, redirects to login and does not loop', async () => {
    const refresh = vi.spyOn(axios, 'post').mockRejectedValue(
      Object.assign(new Error('HTTP 401'), {
        isAxiosError: true,
        response: { status: 401 },
      }),
    );
    const calls = useBackend(() => ({ status: 401 }));
    const location = { href: '/cart' };
    vi.stubGlobal('location', location);

    await expect(http.get('/basket/api/basket')).rejects.toBeTruthy();

    expect(refresh).toHaveBeenCalledTimes(1);
    expect(calls).toHaveLength(1);
    expect(getAccessToken()).toBeNull();
    expect(location.href).toBe('/login');
    vi.unstubAllGlobals();
  });

  it.each([
    ['network errors', new Error('Network Error')],
    [
      'HTTP 503 responses',
      Object.assign(new Error('HTTP 503'), {
        isAxiosError: true,
        response: { status: 503 },
      }),
    ],
  ])('a refresh with %s preserves the session and lets callers retry', async (_label, failure) => {
    const refresh = vi.spyOn(axios, 'post').mockRejectedValueOnce(failure).mockResolvedValue({
      data: { accessToken: 'retry-token' },
    });
    const calls = useBackend((config) => ({
      status: tokenOf(config) === 'Bearer retry-token' ? 200 : 401,
    }));
    const location = { href: '/cart' };
    vi.stubGlobal('location', location);

    await expect(http.get('/basket/api/basket')).rejects.toBeTruthy();

    expect(getAccessToken()).toBe('old-token');
    expect(location.href).toBe('/cart');
    expect(calls).toHaveLength(1);

    const retried = await http.get('/basket/api/basket');

    expect(retried.status).toBe(200);
    expect(refresh).toHaveBeenCalledTimes(2);
    expect(getAccessToken()).toBe('retry-token');
    vi.unstubAllGlobals();
  });

  it('does not replay a request with a refresh result invalidated by logout', async () => {
    let resolveRefresh: ((value: { data: { accessToken: string } }) => void) | undefined;
    const refresh = vi.spyOn(axios, 'post').mockImplementation((url) => {
      if (String(url).includes('/refresh')) {
        return new Promise((resolve) => {
          resolveRefresh = resolve;
        });
      }
      return Promise.resolve({ data: {} });
    });
    const calls = useBackend(() => ({ status: 401 }));
    const location = { href: '/cart' };
    vi.stubGlobal('location', location);

    const request = http.get('/basket/api/basket');
    await vi.waitFor(() => expect(resolveRefresh).toBeDefined());
    await endSession();
    resolveRefresh?.({ data: { accessToken: 'stale-token' } });

    await expect(request).rejects.toBeTruthy();
    expect(calls).toHaveLength(1);
    expect(getAccessToken()).toBeNull();
    expect(location.href).toBe('/login');
    expect(refresh).toHaveBeenCalledTimes(2);
    vi.unstubAllGlobals();
  });

  it('a request that already retried and gets 401 again is not refreshed a second time', async () => {
    const refresh = vi.spyOn(axios, 'post').mockResolvedValue({ data: { accessToken: 'new-token' } });
    const calls = useBackend(() => ({ status: 401 }));
    vi.stubGlobal('location', { href: '/cart' });

    await expect(http.get('/basket/api/basket')).rejects.toBeTruthy();

    expect(refresh).toHaveBeenCalledTimes(1);
    expect(calls).toHaveLength(2);
    vi.unstubAllGlobals();
  });

  it('a 401 from login is shown to the user and does not start a refresh', async () => {
    const refresh = vi.spyOn(axios, 'post');
    useBackend(() => ({ status: 401 }));

    await expect(http.post('/identity/api/auth/login', {})).rejects.toBeTruthy();

    expect(refresh).not.toHaveBeenCalled();
    expect(getAccessToken()).toBe('old-token');
  });
});
