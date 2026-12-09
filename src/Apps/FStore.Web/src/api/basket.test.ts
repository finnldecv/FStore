import { describe, it, expect, vi, beforeEach } from 'vitest';
import { http } from './client';
import { addToBasket, setBasketItem, getBasket, checkoutBasket, clearBasket } from './basket';
import { getMyOrders } from './order';

vi.mock('./client', () => ({
  http: { get: vi.fn(), put: vi.fn(), post: vi.fn(), delete: vi.fn() },
}));

const basket = (quantity: number) => ({
  userId: 'u1',
  items: [{ productId: 'p1', productName: 'Laptop', price: 100, quantity }],
});

describe('basket api', () => {
  beforeEach(() => vi.clearAllMocks());

  it('getBasket reads the caller basket without a user id in the url', async () => {
    vi.mocked(http.get).mockResolvedValueOnce({ data: basket(1) });

    await getBasket();

    expect(http.get).toHaveBeenCalledWith('/basket/api/basket');
  });

  it('getBasket returns null when the caller has no basket', async () => {
    const error = Object.assign(new Error('nf'), { isAxiosError: true, response: { status: 404 } });
    vi.mocked(http.get).mockRejectedValueOnce(error);

    await expect(getBasket()).resolves.toBeNull();
  });

  it('setBasketItem sends only productId and quantity', async () => {
    vi.mocked(http.put).mockResolvedValueOnce({ data: basket(3) });

    await setBasketItem('p1', 3);

    expect(http.put).toHaveBeenCalledWith('/basket/api/basket/items', { productId: 'p1', quantity: 3 });
  });

  it('addToBasket adds to the quantity already in the basket', async () => {
    vi.mocked(http.get).mockResolvedValueOnce({ data: basket(2) });
    vi.mocked(http.put).mockResolvedValueOnce({ data: basket(3) });

    await addToBasket('p1', 1);

    expect(http.put).toHaveBeenCalledWith('/basket/api/basket/items', { productId: 'p1', quantity: 3 });
  });

  it('addToBasket starts from zero when the basket is empty', async () => {
    const error = Object.assign(new Error('nf'), { isAxiosError: true, response: { status: 404 } });
    vi.mocked(http.get).mockRejectedValueOnce(error);
    vi.mocked(http.put).mockResolvedValueOnce({ data: basket(1) });

    await addToBasket('p1', 1);

    expect(http.put).toHaveBeenCalledWith('/basket/api/basket/items', { productId: 'p1', quantity: 1 });
  });

  it('clearBasket deletes the caller basket', async () => {
    vi.mocked(http.delete).mockResolvedValueOnce({});

    await clearBasket();

    expect(http.delete).toHaveBeenCalledWith('/basket/api/basket');
  });

  it('checkoutBasket sends the address and notes only', async () => {
    vi.mocked(http.post).mockResolvedValueOnce({ data: { message: 'ok' } });

    await checkoutBasket({ shippingAddress: '1 Main St', notes: 'n' });

    expect(http.post).toHaveBeenCalledWith('/basket/api/basket/checkout', { shippingAddress: '1 Main St', notes: 'n' });
  });
});

describe('order api', () => {
  it('getMyOrders uses the token-based route', async () => {
    vi.mocked(http.get).mockResolvedValueOnce({ data: [] });

    await getMyOrders();

    expect(http.get).toHaveBeenCalledWith('/order/api/orders/mine');
  });
});
