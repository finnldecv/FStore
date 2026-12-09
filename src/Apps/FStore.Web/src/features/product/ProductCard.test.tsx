import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '../../test/test-utils';
import { ProductCard } from './ProductCard';
import { type Product } from '../../api/catalog';
import * as catalogApi from '../../api/catalog';

vi.mock('../../api/catalog', () => ({
  getCategoryById: vi.fn(),
}));

const mockMutate = vi.fn();
vi.mock('../cart/hooks', () => ({
  useAddToBasket: () => ({ mutate: mockMutate, isPending: false }),
}));

const mockProduct: Product = {
  id: '1',
  name: 'Gaming Laptop',
  description: 'A very fast laptop',
  price: 1499.99,
  currency: 'USD',
  stockQuantity: 5,
  categoryId: 'cat1',
};

describe('ProductCard', () => {
  it('renders product details and category correctly', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValueOnce({
      id: 'cat1',
      name: 'Electronics',
      productCount: 1,
    });

    render(<ProductCard product={mockProduct} />);

    expect(screen.getByText('Gaming Laptop')).toBeInTheDocument();
    expect(screen.getByText('$1499.99')).toBeInTheDocument();

    expect(await screen.findByText('Electronics')).toBeInTheDocument();
  });

  it('calls addToBasket when button is clicked', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValueOnce({
      id: 'cat1', name: 'Electronics', productCount: 1,
    });

    render(<ProductCard product={mockProduct} />);

    await screen.findByText('Electronics');

    const button = screen.getByRole('button', { name: 'Add Gaming Laptop to cart' });
    fireEvent.click(button);

    // Only { productId, quantity }: the server owns the name and price.
    expect(mockMutate).toHaveBeenCalledWith({ productId: '1', quantity: 1 });
  });

  it('disables button when out of stock', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValueOnce({
      id: 'cat1', name: 'Electronics', productCount: 1,
    });

    const outOfStockProduct = { ...mockProduct, stockQuantity: 0 };
    render(<ProductCard product={outOfStockProduct} />);

    await screen.findByText('Electronics');

    const button = screen.getByRole('button', { name: 'Add Gaming Laptop to cart' });
    expect(button).toBeDisabled();
    expect(screen.getByText('Out of stock')).toBeInTheDocument();
  });

  it('links the card to the product page', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValueOnce({ id: 'cat1', name: 'Electronics', productCount: 1 });
    render(<ProductCard product={mockProduct} />);
    await screen.findByText('Electronics');
    const links = screen.getAllByRole('link');
    expect(links.length).toBeGreaterThan(0);
    links.forEach((l) => expect(l).toHaveAttribute('href', '/products/1'));
    expect(screen.queryByRole('button', { name: /details/i })).not.toBeInTheDocument();
  });

  it('shows the placeholder without an image and the picture with one', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValue({ id: 'cat1', name: 'Electronics', productCount: 1 });
    const { unmount } = render(<ProductCard product={mockProduct} />);
    expect(screen.getByRole('img', { name: /no image/i })).toBeInTheDocument();
    unmount();

    render(<ProductCard product={{ ...mockProduct, imageUrl: 'https://cdn.example.com/a.png' }} />);
    expect(screen.getByRole('img', { name: 'Gaming Laptop' })).toHaveAttribute('src', 'https://cdn.example.com/a.png');
  });

  it('falls back to the placeholder when the image fails to load', async () => {
    vi.mocked(catalogApi.getCategoryById).mockResolvedValue({ id: 'cat1', name: 'Electronics', productCount: 1 });
    render(<ProductCard product={{ ...mockProduct, imageUrl: 'https://cdn.example.com/broken.png' }} />);
    fireEvent.error(screen.getByRole('img', { name: 'Gaming Laptop' }));
    expect(screen.getByRole('img', { name: /no image/i })).toBeInTheDocument();
  });
});
