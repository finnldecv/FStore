import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '../../test/test-utils';
import { Routes, Route } from 'react-router-dom';
import { ProductDetailPage } from './ProductDetailPage';
import * as catalogApi from '../../api/catalog';

vi.mock('../../api/catalog', () => ({
  getProductById: vi.fn(),
  getCategoryById: vi.fn(),
}));
vi.mock('../cart/hooks', () => ({
  useAddToBasket: () => ({ mutate: vi.fn(), isPending: false }),
}));

let seq = 0;
const base = { id: 'p1', name: 'Boot', description: 'Warm and dry. '.repeat(20), price: 100, currency: 'USD', categoryId: 'c1' };

const show = async (extra: object) => {
  // The shared test QueryClient caches by id, so every test gets its own product id.
  const id = `p${++seq}`;
  vi.mocked(catalogApi.getProductById).mockResolvedValue({ ...base, id, stockQuantity: 20, ...extra });
  window.history.pushState({}, '', `/products/${id}`);
  render(<Routes><Route path="/products/:id" element={<ProductDetailPage />} /></Routes>);
  return screen.findByRole('heading', { name: 'Boot' });
};

describe('ProductDetailPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(catalogApi.getCategoryById).mockResolvedValue({ id: 'c1', name: 'Shoes', productCount: 1 });
  });

  it.each([
    [0, 'Out of stock', true],
    [3, 'Only 3 left', false],
    [5, 'Only 5 left', false],
  ])('stock %i shows "%s" (add to cart disabled: %s)', async (stock, text, disabled) => {
    await show({ stockQuantity: stock });
    expect(screen.getByText(text)).toBeInTheDocument();
    const add = screen.getByRole('button', { name: /Add to Cart/ });
    if (disabled) expect(add).toBeDisabled();
    else expect(add).toBeEnabled();
  });

  it('shows no stock message above the threshold', async () => {
    await show({ stockQuantity: 6 });
    expect(screen.queryByText(/Only \d+ left/)).toBeNull();
    expect(screen.queryByText('Out of stock')).toBeNull();
    expect(screen.getByRole('button', { name: /Add to Cart/ })).toBeEnabled();
  });

  it('renders both prices on sale and a gallery for several images', async () => {
    await show({ salePrice: 80, imageUrl: 'https://i.test/0.png', imageUrls: ['https://i.test/0.png', 'https://i.test/1.png'] });
    expect(screen.getByText('$80.00', { exact: false })).toBeInTheDocument();
    expect(document.querySelector('s')!.textContent).toContain('$100.00');
    expect(screen.getByRole('button', { name: 'Show image 2 of 2' })).toBeInTheDocument();
  });

  it('sets the tab title and a description of at most 150 characters', async () => {
    await show({});
    expect(document.title).toBe('Boot | FStore');
    const meta = document.querySelector<HTMLMetaElement>('meta[name="description"]')!;
    expect(meta.content.length).toBe(150);
  });
});
