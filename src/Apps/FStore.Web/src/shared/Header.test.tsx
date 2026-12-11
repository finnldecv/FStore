import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '../test/test-utils';
import { Header } from './Header';

vi.mock('../api/basket', () => ({ getBasket: vi.fn() }));
import { getBasket } from '../api/basket';

let auth: Record<string, unknown> = {};
vi.mock('../features/auth/AuthContext', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../features/auth/AuthContext')>();
  return { ...actual, useAuth: () => auth };
});

describe('Header', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('signed out shows Login and Register', () => {
    auth = { userId: null, isAdmin: false, logout: vi.fn() };
    render(<Header />);
    expect(screen.getByRole('link', { name: 'Login' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Register' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /cart/i })).not.toBeInTheDocument();
  });

  it('signed in shows the cart count and an account menu without Admin Panel for customers', async () => {
    auth = { userId: 'u1', email: 'a@b.c', isAdmin: false, logout: vi.fn() };
    vi.mocked(getBasket).mockResolvedValue({
      userId: 'u1',
      items: [{ productId: 'p', productName: 'P', price: 1, quantity: 3 }],
    } as never);
    render(<Header />);
    expect(await screen.findByRole('link', { name: 'Cart, 3 items' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Account menu' }));
    expect(await screen.findByRole('button', { name: 'Logout' })).toBeInTheDocument();
    expect(screen.queryByText(/Manage /)).not.toBeInTheDocument();
  });

  it('a vendor sees Manage products only', () => {
    auth = { userId: 'v1', email: 'v@b.c', isAdmin: false, isVendor: true, logout: vi.fn() };
    vi.mocked(getBasket).mockResolvedValue({ userId: 'v1', items: [] } as never);
    render(<Header />);
    expect(screen.getAllByText('Manage products').length).toBeGreaterThan(0);
    expect(screen.queryByText('Manage orders')).not.toBeInTheDocument();
    expect(screen.queryByText('Manage users')).not.toBeInTheDocument();
    // A vendor who is also a customer keeps their own orders.
    expect(screen.getAllByText('Orders').length).toBeGreaterThan(0);
  });

  it('admins see products, orders and users', () => {
    auth = { userId: 'u1', email: 'a@b.c', isAdmin: true, isVendor: false, logout: vi.fn() };
    vi.mocked(getBasket).mockResolvedValue({ userId: 'u1', items: [] } as never);
    render(<Header />);
    expect(screen.getAllByText('Manage products').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Manage orders').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Manage users').length).toBeGreaterThan(0);
  });
});
