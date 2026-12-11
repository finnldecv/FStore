import { describe, it, expect, vi, beforeEach } from 'vitest';
import { http } from './client';
import { getUsers, getUser, setUserRoles, lockUser, unlockUser } from './users';
import { getMyProducts, assignProductOwner } from './catalog';

vi.mock('./client', () => ({
  http: { get: vi.fn(), put: vi.fn(), post: vi.fn(), delete: vi.fn() },
}));

const paramsOf = (call: unknown[]) => String((call[1] as { params: URLSearchParams }).params);

describe('users and ownership api', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(http.get).mockResolvedValue({ data: {} });
    vi.mocked(http.put).mockResolvedValue({ data: {} });
    vi.mocked(http.post).mockResolvedValue({ data: {} });
  });

  it('getUsers sends only the filters that are set', async () => {
    await getUsers({ search: 'ann', role: 'Vendor', page: 2 });
    const call = vi.mocked(http.get).mock.calls[0];
    expect(call[0]).toBe('/identity/api/users');
    expect(paramsOf(call)).toBe('search=ann&role=Vendor&page=2');

    vi.mocked(http.get).mockClear();
    await getUsers();
    expect(paramsOf(vi.mocked(http.get).mock.calls[0])).toBe('page=1');
  });

  it('getUser, lock and unlock use the user id in the path', async () => {
    await getUser('u1');
    await lockUser('u1');
    await unlockUser('u1');
    expect(http.get).toHaveBeenCalledWith('/identity/api/users/u1');
    expect(http.post).toHaveBeenCalledWith('/identity/api/users/u1/lock');
    expect(http.post).toHaveBeenCalledWith('/identity/api/users/u1/unlock');
  });

  it('setUserRoles replaces the whole set with one PUT', async () => {
    await setUserRoles('u1', ['Customer', 'Vendor']);
    expect(http.put).toHaveBeenCalledWith('/identity/api/users/u1/roles', { roles: ['Customer', 'Vendor'] });
  });

  it('getMyProducts calls the mine endpoint', async () => {
    await getMyProducts(1, 50);
    const call = vi.mocked(http.get).mock.calls[0];
    expect(call[0]).toBe('/catalog/api/products/mine');
    expect(paramsOf(call)).toBe('pageNumber=1&pageSize=50');
  });

  it('assignProductOwner sends the owner id, or null to clear it', async () => {
    await assignProductOwner('p1', 'v1');
    await assignProductOwner('p1', null);
    expect(http.put).toHaveBeenNthCalledWith(1, '/catalog/api/products/p1/owner', { ownerId: 'v1' });
    expect(http.put).toHaveBeenNthCalledWith(2, '/catalog/api/products/p1/owner', { ownerId: null });
  });
});
