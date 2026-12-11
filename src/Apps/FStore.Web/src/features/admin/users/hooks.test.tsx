import { describe, it, expect, vi, beforeEach } from 'vitest';
import { renderHook, waitFor, act } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useLockUser, useSetUserRoles, useUnlockUser, useUser, useUsers } from './hooks';
import { getUser, getUsers, lockUser, setUserRoles, unlockUser } from '../../../api/users';

vi.mock('../../../api/users', () => ({
  getUsers: vi.fn(),
  getUser: vi.fn(),
  setUserRoles: vi.fn(),
  lockUser: vi.fn(),
  unlockUser: vi.fn(),
}));

let auth = { userId: 'admin1', isAdmin: true };
vi.mock('../../auth/AuthContext', () => ({ useAuth: () => auth }));

const setup = () => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const spy = vi.spyOn(client, 'invalidateQueries');
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  );
  return { client, spy, wrapper };
};

const keys = (spy: { mock: { calls: unknown[][] } }) => spy.mock.calls.map((c) => (c[0] as { queryKey: unknown[] }).queryKey);

describe('user hooks', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    auth = { userId: 'admin1', isAdmin: true };
  });

  it('useUsers passes the filters and namespaces the key per user', async () => {
    vi.mocked(getUsers).mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0, hasPreviousPage: false, hasNextPage: false });
    const { client, wrapper } = setup();
    const { result } = renderHook(() => useUsers({ search: 'ann', role: 'Vendor', page: 2 }), { wrapper });
    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(getUsers).toHaveBeenCalledWith({ search: 'ann', role: 'Vendor', page: 2 });
    expect(client.getQueryCache().getAll()[0].queryKey.slice(0, 2)).toEqual(['admin-users', 'admin1']);
  });

  it('does not fetch for a user who is not an admin', () => {
    auth = { userId: 'v1', isAdmin: false };
    const { wrapper } = setup();
    renderHook(() => useUsers({}), { wrapper });
    renderHook(() => useUser('u1'), { wrapper });
    expect(getUsers).not.toHaveBeenCalled();
    expect(getUser).not.toHaveBeenCalled();
  });

  it.each([
    ['roles', () => useSetUserRoles(), (m: ReturnType<typeof useSetUserRoles>) => m.mutateAsync({ id: 'u1', roles: ['Vendor'] }), setUserRoles],
    ['lock', () => useLockUser(), (m: ReturnType<typeof useLockUser>) => m.mutateAsync('u1'), lockUser],
    ['unlock', () => useUnlockUser(), (m: ReturnType<typeof useUnlockUser>) => m.mutateAsync('u1'), unlockUser],
  ] as const)('%s invalidates the users list and the affected user', async (_name, hook, run, api) => {
    vi.mocked(api as (...a: unknown[]) => Promise<unknown>).mockResolvedValue({});
    const { spy, wrapper } = setup();
    const { result } = renderHook(() => hook() as never, { wrapper });
    await act(async () => {
      await run(result.current as never);
    });
    expect(keys(spy)).toEqual([['admin-users', 'admin1'], ['admin-user', 'admin1', 'u1']]);
  });

  it('invalidates even when the server answers 409', async () => {
    vi.mocked(lockUser).mockRejectedValue(new Error('409'));
    const { spy, wrapper } = setup();
    const { result } = renderHook(() => useLockUser(), { wrapper });
    await act(async () => {
      await result.current.mutateAsync('u1').catch(() => undefined);
    });
    expect(keys(spy)).toHaveLength(2);
  });
});
