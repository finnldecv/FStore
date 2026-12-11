import { describe, it, expect, vi, beforeEach } from 'vitest';
import { renderHook, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useBasket } from './hooks';
import { getBasket } from '../../api/basket';

vi.mock('../../api/basket', () => ({
  getBasket: vi.fn(),
  addToBasket: vi.fn(),
  setBasketItem: vi.fn(),
  clearBasket: vi.fn(),
}));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ userId: 'u1' }) }));

describe('useBasket', () => {
  beforeEach(() => vi.clearAllMocks());

  it('re-reads the basket every time it mounts, even inside the global stale time', async () => {
    // The server changes baskets too (cancel restores one, a deleted product leaves one).
    vi.mocked(getBasket)
      .mockResolvedValueOnce({ userId: 'u1', items: [{ productId: 'p', productName: 'Mug', price: 1, quantity: 1 }] })
      .mockResolvedValueOnce({ userId: 'u1', items: [] });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 60_000 } } });
    const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;

    const first = renderHook(() => useBasket(), { wrapper });
    await waitFor(() => expect(first.result.current.data?.items).toHaveLength(1));
    first.unmount();

    const second = renderHook(() => useBasket(), { wrapper });
    await waitFor(() => expect(second.result.current.data?.items).toHaveLength(0));
    expect(getBasket).toHaveBeenCalledTimes(2);
  });
});
