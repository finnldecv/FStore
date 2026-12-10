import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route, useLocation } from 'react-router-dom';
import { AxiosError } from 'axios';
import { AdminOrderListPage } from './AdminOrderListPage';
import { AdminOrderDetailPage } from './AdminOrderDetailPage';
import { deliverOrder, getAdminOrders, getOrderById, shipOrder } from '../../api/order';
import type { Order, PagedOrders } from '../../api/order';

vi.mock('../../api/order', () => ({
  getAdminOrders: vi.fn(),
  getOrderById: vi.fn(),
  shipOrder: vi.fn(),
  deliverOrder: vi.fn(),
}));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ userId: 'admin1', email: 'a@b.c', isAdmin: true }) }));

const Where = () => {
  const l = useLocation();
  return <div data-testid="where">{l.pathname}{l.search}</div>;
};

const wrap = (path: string) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/admin/orders" element={<><AdminOrderListPage /><Where /></>} />
          <Route path="/admin/orders/:id" element={<AdminOrderDetailPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );

const summary = (id: string, status: string) => ({
  id, userId: 'bbbbbbbb-0000-0000-0000-000000000000', status, totalAmount: 124, itemCount: 3, createdAt: '2026-12-01T10:00:00Z',
});

const page = (items: ReturnType<typeof summary>[], over: Partial<PagedOrders> = {}): PagedOrders => ({
  items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1, hasPreviousPage: false, hasNextPage: false, ...over,
});

const order = (status: string, over: Partial<Order> = {}): Order => ({
  id: 'aaaaaaaa-1111-2222-3333-444444444444',
  userId: 'bbbbbbbb-0000-0000-0000-000000000000',
  status,
  totalAmount: 124,
  shippingAddress: '1 Main St',
  notes: 'Leave at the door',
  createdAt: '2026-12-01T10:00:00Z',
  items: [{ productId: 'p1', productName: 'Court Classic', unitPrice: 62, quantity: 2, lineTotal: 124 }],
  ...over,
});

beforeEach(() => {
  vi.clearAllMocks();
});

describe('AdminOrderListPage', () => {
  it('lists orders and links each to its detail page', async () => {
    vi.mocked(getAdminOrders).mockResolvedValue(page([summary('aaaaaaaa-1', 'Paid')]));
    wrap('/admin/orders');

    expect(await screen.findByText('aaaaaaaa')).toBeInTheDocument();
    expect(screen.getByText('$124.00')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open' })).toHaveAttribute('href', '/admin/orders/aaaaaaaa-1');
    expect(getAdminOrders).toHaveBeenCalledWith(undefined, 1);
  });

  it('filters by status through the pills and shows the filter in the URL', async () => {
    vi.mocked(getAdminOrders).mockResolvedValue(page([summary('aaaaaaaa-1', 'Paid')]));
    wrap('/admin/orders');
    await screen.findByText('aaaaaaaa');

    fireEvent.click(screen.getByRole('button', { name: 'Paid' }));

    await waitFor(() => expect(getAdminOrders).toHaveBeenLastCalledWith('Paid', 1));
    expect(screen.getByTestId('where')).toHaveTextContent('/admin/orders?status=Paid');
    expect(screen.getByRole('button', { name: 'Paid' })).toHaveAttribute('aria-pressed', 'true');

    fireEvent.click(screen.getByRole('button', { name: 'All' }));
    await waitFor(() => expect(getAdminOrders).toHaveBeenLastCalledWith(undefined, 1));
  });

  it('pages through the results and returns to page 1 when the filter changes', async () => {
    vi.mocked(getAdminOrders).mockResolvedValue(
      page([summary('aaaaaaaa-1', 'Paid')], { totalPages: 3, hasNextPage: true, totalCount: 41 }),
    );
    wrap('/admin/orders?page=2&status=Shipped');

    await waitFor(() => expect(getAdminOrders).toHaveBeenCalledWith('Shipped', 2));

    fireEvent.click(screen.getByRole('button', { name: 'Paid' }));
    await waitFor(() => expect(getAdminOrders).toHaveBeenLastCalledWith('Paid', 1));
  });

  it('disables Next while the next page is still loading', async () => {
    let resolvePage2: (value: PagedOrders) => void = () => {};
    const page2 = new Promise<PagedOrders>((resolve) => { resolvePage2 = resolve; });
    vi.mocked(getAdminOrders)
      .mockResolvedValueOnce(page([summary('aaaaaaaa-1', 'Paid')], { totalPages: 3, hasNextPage: true }))
      .mockReturnValueOnce(page2);
    wrap('/admin/orders');

    await screen.findByText('aaaaaaaa');
    const next = screen.getByRole('button', { name: 'Next' });
    fireEvent.click(next);

    await waitFor(() => expect(screen.getByTestId('where')).toHaveTextContent('/admin/orders?page=2'));
    await waitFor(() => expect(getAdminOrders).toHaveBeenLastCalledWith(undefined, 2));

    fireEvent.click(next);

    expect(screen.getByTestId('where')).toHaveTextContent('/admin/orders?page=2');
    expect(getAdminOrders).toHaveBeenCalledTimes(2);

    await act(async () => {
      resolvePage2(page([summary('cccccccc-3', 'Paid')], {
        pageNumber: 2, totalCount: 41, totalPages: 3, hasPreviousPage: true, hasNextPage: true,
      }));
    });
    expect(await screen.findByText('cccccccc')).toBeInTheDocument();
  });

  it('ignores an unknown status in the URL', async () => {
    vi.mocked(getAdminOrders).mockResolvedValue(page([]));
    wrap('/admin/orders?status=Nonsense');

    expect(await screen.findByText('No orders match this filter.')).toBeInTheDocument();
    expect(getAdminOrders).toHaveBeenCalledWith(undefined, 1);
  });

  it('shows an error when the list cannot load', async () => {
    vi.mocked(getAdminOrders).mockRejectedValue(new Error('boom'));
    wrap('/admin/orders');
    expect(await screen.findByText('Failed to load orders.')).toBeInTheDocument();
  });
});

describe('AdminOrderDetailPage', () => {
  const open = () => wrap('/admin/orders/aaaaaaaa-1111-2222-3333-444444444444');

  it('shows a "Ship order" button for a Paid order and nothing else', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order('Paid'));
    open();

    expect(await screen.findByRole('button', { name: 'Ship order' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Mark delivered' })).not.toBeInTheDocument();
    expect(screen.getByText('Leave at the door')).toBeInTheDocument();
    expect(screen.getByText('Court Classic')).toBeInTheDocument();
  });

  it('treats the legacy Confirmed status as shippable', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order('Confirmed'));
    open();
    expect(await screen.findByRole('button', { name: 'Ship order' })).toBeInTheDocument();
  });

  it('shows "Mark delivered" for a Shipped order', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order('Shipped'));
    open();
    expect(await screen.findByRole('button', { name: 'Mark delivered' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Ship order' })).not.toBeInTheDocument();
  });

  it.each(['Pending', 'StockReserved', 'Delivered', 'Cancelled'])('has no action button for %s', async (status) => {
    vi.mocked(getOrderById).mockResolvedValue(order(status));
    open();
    await screen.findByText('Order Summary');
    expect(screen.queryByRole('button', { name: /ship order|mark delivered/i })).not.toBeInTheDocument();
  });

  it('shows the cancellation reason of a cancelled order', async () => {
    vi.mocked(getOrderById).mockResolvedValue(order('Cancelled', { cancellationReason: 'payment declined' }));
    open();
    expect(await screen.findByText('payment declined')).toBeInTheDocument();
  });

  it('ships once per click, disables the button meanwhile and reloads the order', async () => {
    let resolveShip: (o: Order) => void = () => {};
    vi.mocked(shipOrder).mockReturnValue(new Promise<Order>((r) => { resolveShip = r; }));
    vi.mocked(getOrderById).mockResolvedValueOnce(order('Paid')).mockResolvedValue(order('Shipped'));
    open();

    const button = await screen.findByRole('button', { name: 'Ship order' });
    fireEvent.click(button);
    fireEvent.click(button);

    const busy = await screen.findByRole('button', { name: 'Shipping...' });
    expect(busy).toBeDisabled();
    expect(shipOrder).toHaveBeenCalledTimes(1);
    expect(shipOrder).toHaveBeenCalledWith('aaaaaaaa-1111-2222-3333-444444444444');

    resolveShip(order('Shipped'));
    expect(await screen.findByRole('button', { name: 'Mark delivered' })).toBeInTheDocument();
  });

  it('keeps the mutation pending until the order refresh finishes', async () => {
    let resolveShip: (value: Order) => void = () => {};
    let resolveRefresh: (value: Order) => void = () => {};
    vi.mocked(shipOrder).mockReturnValue(new Promise((resolve) => { resolveShip = resolve; }));
    vi.mocked(getOrderById)
      .mockResolvedValueOnce(order('Paid'))
      .mockReturnValueOnce(new Promise((resolve) => { resolveRefresh = resolve; }));
    open();

    fireEvent.click(await screen.findByRole('button', { name: 'Ship order' }));
    await act(async () => {
      resolveShip(order('Shipped'));
    });
    await waitFor(() => expect(getOrderById).toHaveBeenCalledTimes(2));

    const busy = screen.getByRole('button', { name: 'Shipping...' });
    expect(busy).toBeDisabled();
    fireEvent.click(busy);
    expect(shipOrder).toHaveBeenCalledTimes(1);

    await act(async () => {
      resolveRefresh(order('Shipped'));
    });
    expect(await screen.findByRole('button', { name: 'Mark delivered' })).toBeInTheDocument();
  });

  it('marks a shipped order delivered', async () => {
    vi.mocked(deliverOrder).mockResolvedValue(order('Delivered'));
    vi.mocked(getOrderById).mockResolvedValueOnce(order('Shipped')).mockResolvedValue(order('Delivered'));
    open();

    fireEvent.click(await screen.findByRole('button', { name: 'Mark delivered' }));

    await waitFor(() => expect(deliverOrder).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Mark delivered' })).not.toBeInTheDocument());
  });

  it('shows the server message on a 409 and refreshes the order', async () => {
    const conflict = new AxiosError('conflict', 'ERR_BAD_REQUEST', undefined, undefined, {
      status: 409,
      data: { error: 'Cannot ship an order in status Shipped' },
      statusText: 'Conflict',
      headers: {},
      config: {} as never,
    });
    vi.mocked(shipOrder).mockRejectedValue(conflict);
    vi.mocked(getOrderById).mockResolvedValueOnce(order('Paid')).mockResolvedValue(order('Shipped'));
    open();

    fireEvent.click(await screen.findByRole('button', { name: 'Ship order' }));

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Cannot ship an order in status Shipped')).toBeInTheDocument();
    // The page now shows what the server has: shipped, so the next step is delivery.
    expect(await screen.findByRole('button', { name: 'Mark delivered' })).toBeInTheDocument();
    expect(getOrderById).toHaveBeenCalledTimes(2);
  });

  it('shows "Order not found" when the order cannot load', async () => {
    vi.mocked(getOrderById).mockRejectedValue(new Error('404'));
    open();
    expect(await screen.findByText('Order not found.')).toBeInTheDocument();
  });
});
