import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { AxiosError } from 'axios';
import { AdminProductListPage } from './AdminProductListPage';
import { ProductFormPage } from './ProductFormPage';
import { assignProductOwner, getCategories, getMyProducts, getProductById, getProducts } from '../../api/catalog';
import type { Product } from '../../api/catalog';
import { getUsers } from '../../api/users';
import { http } from '../../api/client';

vi.mock('../../api/client', () => ({ http: { post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));
vi.mock('../../api/catalog', () => ({
  getCategories: vi.fn(),
  getProducts: vi.fn(),
  getMyProducts: vi.fn(),
  getProductById: vi.fn(),
  assignProductOwner: vi.fn(),
}));
vi.mock('../../api/users', () => ({ getUsers: vi.fn() }));

let auth: Record<string, unknown> = {};
vi.mock('../auth/AuthContext', () => ({ useAuth: () => auth }));

const wrap = (ui: React.ReactNode, path = '/') =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  );

const product = (id: string, ownerId: string | null | undefined): Product => ({
  id, name: `Item ${id}`, description: 'd', price: 10, currency: 'USD', stockQuantity: 3, categoryId: 'c1', ownerId,
});

const paged = (items: Product[]) => ({
  items, totalCount: items.length, pageNumber: 1, pageSize: 50, totalPages: 1, hasPreviousPage: false, hasNextPage: false,
});

const vendors = {
  items: [{ id: 'V1', email: 'v1@x.test', displayName: 'Vera Vendor', roles: ['Vendor'], isLocked: false, createdAt: '2026-12-01T10:00:00Z' }],
  totalCount: 1, pageNumber: 1, pageSize: 50, totalPages: 1, hasPreviousPage: false, hasNextPage: false,
};

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(getCategories).mockResolvedValue([{ id: 'c1', name: 'Shoes', productCount: 1 }]);
  vi.mocked(getUsers).mockResolvedValue(vendors);
});

describe('product list as a Vendor', () => {
  beforeEach(() => {
    auth = { userId: 'V1', email: 'v1@x.test', isAdmin: false, isVendor: true };
    vi.mocked(getMyProducts).mockResolvedValue(paged([product('p1', 'V1')]));
  });

  it('reads the mine endpoint, never the full list or the users list', async () => {
    wrap(<AdminProductListPage />);
    expect(await screen.findByText('Item p1')).toBeInTheDocument();
    expect(getMyProducts).toHaveBeenCalled();
    expect(getProducts).not.toHaveBeenCalled();
    expect(getUsers).not.toHaveBeenCalled();
  });

  it('has no owner column and shows Edit and Delete on their own product', async () => {
    wrap(<AdminProductListPage />);
    await screen.findByText('Item p1');
    expect(screen.queryByRole('columnheader', { name: 'Owner' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Edit' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Delete' })).toBeInTheDocument();
  });

  it('shows no buttons on a product that is not theirs', async () => {
    vi.mocked(getMyProducts).mockResolvedValue(paged([product('p1', 'V1'), product('p2', 'OTHER')]));
    wrap(<AdminProductListPage />);
    await screen.findByText('Item p2');
    expect(screen.getAllByRole('link', { name: 'Edit' })).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: 'Delete' })).toHaveLength(1);
  });

  it('shows the server message when the delete is refused with 403', async () => {
    vi.mocked(http.delete).mockRejectedValue(
      new AxiosError('fail', 'ERR', undefined, undefined, { status: 403, data: { error: 'You do not own this product.' } } as never),
    );
    wrap(<AdminProductListPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Delete' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    expect(await within(dialog).findByText('You do not own this product.')).toBeInTheDocument();
  });

  it('shows a friendly empty state', async () => {
    vi.mocked(getMyProducts).mockResolvedValue(paged([]));
    wrap(<AdminProductListPage />);
    expect(await screen.findByText(/You have no products yet/)).toBeInTheDocument();
  });

  it('does not offer the owner control on the product form', async () => {
    vi.mocked(getProductById).mockResolvedValue(product('p1', 'V1'));
    wrap(
      <Routes><Route path="/admin/products/edit/:id" element={<ProductFormPage />} /></Routes>,
      '/admin/products/edit/p1',
    );
    await screen.findByRole('heading', { name: 'Edit Product' });
    expect(screen.queryByText('Assign owner')).not.toBeInTheDocument();
  });
});

describe('product list as an Admin', () => {
  beforeEach(() => {
    auth = { userId: 'A1', email: 'a@x.test', isAdmin: true, isVendor: false };
    vi.mocked(getProducts).mockResolvedValue(paged([product('p1', 'V1'), product('p2', null), product('p3', 'A1'), product('p4', 'GONE')]));
  });

  it('lists every product with an owner column: name, Unowned, You, or the id', async () => {
    wrap(<AdminProductListPage />);
    expect(await screen.findByText('Item p1')).toBeInTheDocument();
    expect(getMyProducts).not.toHaveBeenCalled();
    expect(screen.getByRole('columnheader', { name: 'Owner' })).toBeInTheDocument();
    expect(await screen.findByText('Vera Vendor')).toBeInTheDocument();
    expect(screen.getByText('Unowned')).toBeInTheDocument();
    expect(screen.getByText('You')).toBeInTheDocument();
    expect(screen.getByText('GONE')).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'Edit' })).toHaveLength(4);
  });
});

describe('owner control', () => {
  const renderEdit = () =>
    wrap(
      <Routes><Route path="/admin/products/edit/:id" element={<ProductFormPage />} /></Routes>,
      '/admin/products/edit/p1',
    );

  beforeEach(() => {
    auth = { userId: 'A1', email: 'a@x.test', isAdmin: true, isVendor: false };
    vi.mocked(getProductById).mockResolvedValue(product('p1', null));
  });

  it('lists only Vendor users and assigns the chosen one', async () => {
    vi.mocked(assignProductOwner).mockResolvedValue(product('p1', 'V1'));
    renderEdit();
    const picker = await screen.findByLabelText('Assign to a vendor');
    await screen.findByRole('option', { name: /Vera Vendor/ });
    expect(getUsers).toHaveBeenCalledWith({ role: 'Vendor', pageSize: 50 });
    expect(screen.getByRole('button', { name: 'Assign owner' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Clear owner' })).toBeDisabled();

    fireEvent.change(picker, { target: { value: 'V1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Assign owner' }));
    await waitFor(() => expect(assignProductOwner).toHaveBeenCalledWith('p1', 'V1'));
    expect(await screen.findByText('Owner assigned.')).toBeInTheDocument();
    expect(screen.getByText('Vera Vendor', { selector: 'strong' })).toBeInTheDocument();
  });

  it('clears the owner', async () => {
    vi.mocked(getProductById).mockResolvedValue(product('p1', 'V1'));
    vi.mocked(assignProductOwner).mockResolvedValue(product('p1', null));
    renderEdit();
    fireEvent.click(await screen.findByRole('button', { name: 'Clear owner' }));
    await waitFor(() => expect(assignProductOwner).toHaveBeenCalledWith('p1', null));
    expect(await screen.findByText('Owner cleared.')).toBeInTheDocument();
    expect(screen.getByText('Unowned')).toBeInTheDocument();
  });

  it('is not shown on the create form', async () => {
    wrap(<Routes><Route path="/admin/products/create" element={<ProductFormPage />} /></Routes>, '/admin/products/create');
    await screen.findByRole('heading', { name: 'Create New Product' });
    expect(screen.queryByText('Owner')).not.toBeInTheDocument();
  });
});
