import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '../../test/test-utils';
import { ProductListPage } from './ProductListPage';
import * as catalogApi from '../../api/catalog';

vi.mock('../../api/catalog', () => ({
  getProducts: vi.fn(),
  getCategories: vi.fn(),
  getCategoryById: vi.fn(),
}));
vi.mock('../cart/hooks', () => ({
  useAddToBasket: () => ({ mutate: vi.fn(), isPending: false }),
}));

const page = { items: [], totalCount: 0, pageNumber: 1, pageSize: 12, totalPages: 1, hasPreviousPage: false, hasNextPage: false };

describe('ProductListPage category pills', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(catalogApi.getProducts).mockResolvedValue(page);
    vi.mocked(catalogApi.getCategories).mockResolvedValue([
      { id: 'c1', name: 'Phones', productCount: 1 },
      { id: 'c2', name: 'Laptops', productCount: 1 },
    ]);
  });

  it('selecting a pill filters by category and All clears it', async () => {
    render(<ProductListPage />);
    fireEvent.click(await screen.findByRole('button', { name: 'Phones' }));
    await waitFor(() =>
      expect(vi.mocked(catalogApi.getProducts).mock.calls.some((c) => c[1] === 'c1')).toBe(true),
    );
    expect(screen.getByRole('button', { name: 'Phones' })).toHaveAttribute('aria-pressed', 'true');

    fireEvent.click(screen.getByRole('button', { name: 'All' }));
    await waitFor(() => {
      const last = vi.mocked(catalogApi.getProducts).mock.calls.at(-1)!;
      expect(last[1]).toBe('');
    });
    expect(screen.getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true');
  });
});
