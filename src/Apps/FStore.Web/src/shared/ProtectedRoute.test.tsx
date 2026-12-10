import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Routes, Route, useLocation } from 'react-router-dom';
import { ProtectedRoute, AdminRoute } from './ProtectedRoute';

const auth = { userId: null as string | null, isAdmin: false, isLoading: false };
vi.mock('../features/auth/AuthContext', () => ({ useAuth: () => auth }));

const LoginProbe = () => {
  const location = useLocation();
  const from = (location.state as { from?: { pathname: string } } | null)?.from?.pathname;
  return <div>login page from={from ?? 'none'}</div>;
};

const renderAt = (path: string) =>
  render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/" element={<div>home</div>} />
        <Route path="/login" element={<LoginProbe />} />
        <Route element={<ProtectedRoute />}>
          <Route path="/orders" element={<div>orders page</div>} />
        </Route>
        <Route element={<AdminRoute />}>
          <Route path="/admin/products" element={<div>admin page</div>} />
          <Route path="/admin/orders" element={<div>admin orders page</div>} />
        </Route>
      </Routes>
    </MemoryRouter>,
  );

describe('route guards', () => {
  beforeEach(() => {
    auth.userId = null;
    auth.isAdmin = false;
    auth.isLoading = false;
  });

  it('sends a signed-out visitor to /login and remembers where they were going', () => {
    renderAt('/orders');
    expect(screen.getByText('login page from=/orders')).toBeInTheDocument();
  });

  it('lets a signed-in customer reach /orders', () => {
    auth.userId = 'u1';
    renderAt('/orders');
    expect(screen.getByText('orders page')).toBeInTheDocument();
  });

  it('sends a customer from /admin/products to /', () => {
    auth.userId = 'u1';
    renderAt('/admin/products');
    expect(screen.getByText('home')).toBeInTheDocument();
  });

  it('sends a signed-out visitor from /admin/products to /login', () => {
    renderAt('/admin/products');
    expect(screen.getByText('login page from=/admin/products')).toBeInTheDocument();
  });

  it('lets an admin reach /admin/products', () => {
    auth.userId = 'a1';
    auth.isAdmin = true;
    renderAt('/admin/products');
    expect(screen.getByText('admin page')).toBeInTheDocument();
  });

  it('shows the spinner and does not redirect while the session is loading', () => {
    auth.isLoading = true;
    renderAt('/orders');
    expect(screen.getByRole('status')).toBeInTheDocument();
    expect(screen.queryByText(/login page/)).not.toBeInTheDocument();
    expect(screen.queryByText('orders page')).not.toBeInTheDocument();
  });

  it('keeps a customer out of /admin/orders and lets an admin in', () => {
    auth.userId = 'u1';
    const customer = renderAt('/admin/orders');
    expect(screen.getByText('home')).toBeInTheDocument();
    customer.unmount();

    auth.isAdmin = true;
    renderAt('/admin/orders');
    expect(screen.getByText('admin orders page')).toBeInTheDocument();
  });
});
