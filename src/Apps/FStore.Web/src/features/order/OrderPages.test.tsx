import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { OrderHistoryPage } from './OrderHistoryPage';
import { OrderDetailPage } from './OrderDetailPage';
import { canCancelOrder } from './orderRules';
import { cancelOrder, getMyOrders, getOrderById } from '../../api/order';
import type { Order } from '../../api/order';

vi.mock('../../api/order', () => ({ getMyOrders: vi.fn(), getOrderById: vi.fn(), cancelOrder: vi.fn() }));

let currentUser = 'u1';
vi.mock('../auth/AuthContext', () => ({
  useAuth: () => ({ userId: currentUser, email: 'test@test.com', isAdmin: false }),
}));

const wrap = (ui: React.ReactNode, path = '/') =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  );

const order = (over: Partial<Order> = {}): Order => ({
  id: 'aaaaaaaa-1111-2222-3333-444444444444',
  userId: 'u1',
  status: 'Pending',
  totalAmount: 2050,
  shippingAddress: '1 Main St',
  createdAt: '2026-12-01T10:00:00Z',
  items: [
    { productId: 'p1', productName: 'Laptop', unitPrice: 1000, quantity: 2, lineTotal: 2000 },
    { productId: 'p2', productName: 'Mouse', unitPrice: 50, quantity: 1, lineTotal: 50 },
  ],
  ...over,
});

beforeEach(() => {
  vi.clearAllMocks();
  currentUser = 'u1';
});

describe('OrderHistoryPage', () => {
  it('does not show a previous user\'s cached orders to the next user on the same QueryClient', async () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 60_000 } } });
    const ui = (
      <QueryClientProvider client={client}>
        <MemoryRouter><OrderHistoryPage /></MemoryRouter>
      </QueryClientProvider>
    );

    vi.mocked(getMyOrders).mockResolvedValue([order({ id: 'aaaaaaaa-owned-by-A' })]);
    const first = render(ui);
    expect(await screen.findByText(/aaaaaaaa/)).toBeInTheDocument();
    first.unmount();

    currentUser = 'u2';
    vi.mocked(getMyOrders).mockResolvedValue([]);
    render(ui);
    expect(screen.queryByText(/aaaaaaaa/)).not.toBeInTheDocument();
    expect(await screen.findByText(/No orders yet/i)).toBeInTheDocument();
  });

  it('lists orders with the status badge variant from ui-context', async () => {
    vi.mocked(getMyOrders).mockResolvedValue([
      order({ id: 'a-1', status: 'Pending' }),
      order({ id: 'b-1', status: 'StockReserved' }),
      order({ id: 'c-1', status: 'Paid' }),
      order({ id: 'd-1', status: 'Shipped' }),
      order({ id: 'e-1', status: 'Delivered' }),
      order({ id: 'f-1', status: 'Cancelled' }),
    ]);
    wrap(<OrderHistoryPage />);

    const cls = async (name: string) => (await screen.findByText(name)).className;
    expect(await cls('Pending')).toContain('bg-secondary');
    expect(await cls('StockReserved')).toContain('bg-info');
    expect(await cls('Paid')).toContain('bg-success');
    expect(await cls('Shipped')).toContain('bg-primary');
    expect(await cls('Delivered')).toContain('bg-dark');
    expect(await cls('Cancelled')).toContain('bg-danger');
  });

  it('shows the cancellation reason under a cancelled order only', async () => {
    vi.mocked(getMyOrders).mockResolvedValue([
      order({ id: 'a-1', status: 'Cancelled', cancellationReason: 'payment declined' }),
      order({ id: 'b-1', status: 'Paid', cancellationReason: null }),
    ]);
    wrap(<OrderHistoryPage />);

    expect(await screen.findByText('payment declined')).toBeInTheDocument();
    expect(screen.getAllByText(/declined/)).toHaveLength(1);
  });

  it('shows the empty state', async () => {
    vi.mocked(getMyOrders).mockResolvedValue([]);
    wrap(<OrderHistoryPage />);
    expect(await screen.findByText('No orders yet')).toBeInTheDocument();
  });

  it('shows the error state', async () => {
    vi.mocked(getMyOrders).mockRejectedValue(new Error('boom'));
    wrap(<OrderHistoryPage />);
    expect(await screen.findByText('Failed to load orders.')).toBeInTheDocument();
  });
});

describe('OrderDetailPage', () => {
  const renderDetail = () =>
    wrap(
      <Routes>
        <Route path="/orders/:id" element={<OrderDetailPage />} />
      </Routes>,
      '/orders/o1',
    );

  it('shows items, totals and the badge', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order({ status: 'Paid' }));
    renderDetail();
    expect(await screen.findByText('Laptop')).toBeInTheDocument();
    expect(screen.getByText('$1000.00')).toBeInTheDocument();
    expect(screen.getByText('$2050.00')).toBeInTheDocument();
    expect((await screen.findByText('Paid')).className).toContain('bg-success');
  });

  it.each(['Pending', 'StockReserved', 'Paid', 'Confirmed'])('offers cancel for %s', async (status) => {
    vi.mocked(getOrderById).mockResolvedValue(order({ status }));
    renderDetail();
    expect(await screen.findByRole('button', { name: 'Cancel Order' })).toBeInTheDocument();
  });

  it.each(['Shipped', 'Delivered', 'Cancelled'])('hides cancel for %s', async (status) => {
    vi.mocked(getOrderById).mockResolvedValue(order({ status }));
    renderDetail();
    await screen.findByText('Laptop');
    expect(screen.queryByRole('button', { name: 'Cancel Order' })).not.toBeInTheDocument();
  });

  describe('cancelling', () => {
    afterEach(() => vi.restoreAllMocks());

    it('asks first, then cancels', async () => {
      vi.mocked(getOrderById).mockResolvedValue(order());
      vi.mocked(cancelOrder).mockResolvedValue();
      const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValueOnce(true);
      renderDetail();
      const button = await screen.findByRole('button', { name: 'Cancel Order' });

      fireEvent.click(button);
      expect(cancelOrder).not.toHaveBeenCalled();

      fireEvent.click(button);
      await waitFor(() => expect(cancelOrder).toHaveBeenCalledWith('o1', 'Cancelled by customer'));
      expect(confirm).toHaveBeenCalledTimes(2);
    });
  });

  it('shows why a cancelled order was cancelled, and only for cancelled orders', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order({ status: 'Cancelled', cancellationReason: 'payment declined' }));
    renderDetail();
    expect(await screen.findByText(/Reason for cancellation: payment declined/)).toBeInTheDocument();
  });

  it('shows no reason for an order that is not cancelled', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order({ status: 'Paid', cancellationReason: 'stale' }));
    renderDetail();
    await screen.findByText('Laptop');
    expect(screen.queryByText(/Reason for cancellation/)).not.toBeInTheDocument();
  });

  it('shows not found on error', async () => {
    vi.mocked(getOrderById).mockRejectedValue(new Error('404'));
    renderDetail();
    expect(await screen.findByText('Order not found.')).toBeInTheDocument();
  });
});

describe('canCancelOrder', () => {
  it('matches the domain rule', () => {
    expect(canCancelOrder('Paid')).toBe(true);
    expect(canCancelOrder('Shipped')).toBe(false);
  });
});
