import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { AdminProductListPage } from './AdminProductListPage';
import { ProductFormPage } from './ProductFormPage';
import { getCategories, getProducts, getProductById } from '../../api/catalog';
import { http } from '../../api/client';

vi.mock('../../api/client', () => ({ http: { post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));
vi.mock('../../api/catalog', () => ({
  getCategories: vi.fn(),
  getProducts: vi.fn(),
  getMyProducts: vi.fn(),
  getProductById: vi.fn(),
  assignProductOwner: vi.fn(),
}));
vi.mock('../../api/users', () => ({ getUsers: vi.fn().mockResolvedValue({ items: [], totalCount: 0 }) }));
vi.mock('../auth/AuthContext', () => ({
  useAuth: () => ({ userId: 'admin1', email: 'a@b.c', isAdmin: true, isVendor: false }),
}));

const wrap = (ui: React.ReactNode, path = '/') => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </QueryClientProvider>,
  );
};

const product = { id: 'p1', name: 'Laptop', description: 'Fast', price: 999, currency: 'USD', stockQuantity: 4, categoryId: 'c1' };

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(getCategories).mockResolvedValue([{ id: 'c1', name: 'Electronics', productCount: 1 }]);
});

describe('AdminProductListPage', () => {
  beforeEach(() => {
    vi.mocked(getProducts).mockResolvedValue({
      items: [product], totalCount: 1, pageNumber: 1, pageSize: 100, totalPages: 1, hasPreviousPage: false, hasNextPage: false,
    });
  });

  it('lists products with category, price and stock', async () => {
    wrap(<AdminProductListPage />);
    expect(await screen.findByText('Laptop')).toBeInTheDocument();
    expect(await screen.findByText('Electronics')).toBeInTheDocument();
    expect(screen.getByText('$999.00')).toBeInTheDocument();
  });

  it('asks for confirmation before deleting', async () => {
    vi.mocked(http.delete).mockResolvedValue({});
    wrap(<AdminProductListPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Delete' }));

    expect(await screen.findByText(/Are you sure/i)).toBeInTheDocument();
    expect(http.delete).not.toHaveBeenCalled();

    fireEvent.click(screen.getAllByRole('button', { name: 'Delete' }).at(-1)!);
    await waitFor(() => expect(http.delete).toHaveBeenCalledWith('/catalog/api/products/p1'));
  });
});

describe('ProductFormPage', () => {
  const renderCreate = () =>
    wrap(
      <Routes>
        <Route path="/admin/products/create" element={<ProductFormPage />} />
        <Route path="/admin/products" element={<div>product list</div>} />
      </Routes>,
      '/admin/products/create',
    );

  const fill = async (values: { name?: string; price?: string; stock?: string }) => {
    fireEvent.change(await screen.findByLabelText('Product Name'), { target: { value: values.name ?? 'Phone' } });
    await screen.findByRole('option', { name: 'Electronics' });
    fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'c1' } });
    fireEvent.change(screen.getByLabelText('Description'), { target: { value: 'Nice' } });
    fireEvent.change(screen.getByLabelText(/Price/), { target: { value: values.price ?? '10' } });
    fireEvent.change(screen.getByLabelText('Stock Quantity'), { target: { value: values.stock ?? '5' } });
  };
  const submit = () => fireEvent.submit(screen.getByRole('button', { name: 'Create Product' }).closest('form')!);

  it('rejects a blank name', async () => {
    renderCreate();
    await fill({ name: '   ' });
    submit();
    expect(await screen.findByText('Product name is required.')).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();
  });

  it('scrolls a form error into view, since the form is long', async () => {
    const scrollIntoView = vi.fn();
    Element.prototype.scrollIntoView = scrollIntoView;
    renderCreate();
    await fill({ name: '   ' });
    submit();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Product name is required.');
    expect(scrollIntoView).toHaveBeenCalled();
  });

  it('rejects a price of 0', async () => {
    renderCreate();
    await fill({ price: '0' });
    submit();
    expect(await screen.findByText('Price must be greater than 0.')).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();
  });

  it('keeps a negative stock out of the payload', async () => {
    renderCreate();
    await fill({ stock: '-3' });
    submit();
    // The input parses to a number; -3 must never reach the API.
    expect(await screen.findByText('Stock cannot be negative.')).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();
  });

  it('creates the product with the entered values', async () => {
    vi.mocked(http.post).mockResolvedValue({});
    renderCreate();
    await fill({});
    submit();
    await waitFor(() =>
      expect(http.post).toHaveBeenCalledWith('/catalog/api/products', {
        name: 'Phone', description: 'Nice', price: 10, stockQuantity: 5, categoryId: 'c1', imageUrl: '', salePrice: null, additionalImageUrls: [],
      }),
    );
    expect(await screen.findByText('product list')).toBeInTheDocument();
  });

  it('sends a sale price and the additional images, skipping blank fields', async () => {
    vi.mocked(http.post).mockResolvedValue({});
    renderCreate();
    await fill({ price: '100' });
    fireEvent.change(screen.getByLabelText(/Sale price/), { target: { value: '80' } });
    fireEvent.change(screen.getByLabelText('Additional image 1'), { target: { value: ' https://i.test/1.png ' } });
    fireEvent.change(screen.getByLabelText('Additional image 3'), { target: { value: 'https://i.test/3.png' } });
    submit();
    await waitFor(() => expect(http.post).toHaveBeenCalled());
    expect(vi.mocked(http.post).mock.calls[0][1]).toMatchObject({
      salePrice: 80, additionalImageUrls: ['https://i.test/1.png', 'https://i.test/3.png'],
    });
  });

  it.each(['100', '120', '0'])('rejects a sale price of %s on a price of 100', async (sale) => {
    renderCreate();
    await fill({ price: '100' });
    fireEvent.change(screen.getByLabelText(/Sale price/), { target: { value: sale } });
    submit();
    expect(await screen.findByText(/Sale price must be/)).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();
  });

  it('rejects a sale price with more than two decimals and accepts two', async () => {
    vi.mocked(http.post).mockResolvedValue({});
    renderCreate();
    await fill({ price: '100' });
    fireEvent.change(screen.getByLabelText(/Sale price/), { target: { value: '80.001' } });
    submit();
    expect(await screen.findByText('Sale price can have at most 2 decimal places.')).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText(/Sale price/), { target: { value: '80.50' } });
    submit();
    await waitFor(() => expect(http.post).toHaveBeenCalled());
  });

  it('rejects an additional image that is not an http URL', async () => {
    renderCreate();
    await fill({});
    fireEvent.change(screen.getByLabelText('Additional image 2'), { target: { value: 'javascript:alert(1)' } });
    submit();
    expect(await screen.findByText(/Additional images must be absolute/)).toBeInTheDocument();
    expect(http.post).not.toHaveBeenCalled();
  });

  it('edit mode loads the product and updates it with PUT', async () => {
    vi.mocked(getProductById).mockResolvedValue(product);
    vi.mocked(http.put).mockResolvedValue({});
    wrap(
      <Routes>
        <Route path="/admin/products/edit/:id" element={<ProductFormPage />} />
        <Route path="/admin/products" element={<div>product list</div>} />
      </Routes>,
      '/admin/products/edit/p1',
    );
    await screen.findByRole('heading', { name: 'Edit Product' });
    fireEvent.change(screen.getByLabelText('Product Name'), { target: { value: 'Laptop Pro' } });
    fireEvent.submit(screen.getByRole('button', { name: 'Save Changes' }).closest('form')!);
    await waitFor(() => expect(http.put).toHaveBeenCalled());
    expect(vi.mocked(http.put).mock.calls[0][0]).toBe('/catalog/api/products/p1');
    expect(vi.mocked(http.put).mock.calls[0][1]).toMatchObject({ id: 'p1', name: 'Laptop Pro', price: 999 });
  });
});
