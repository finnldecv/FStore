import type { ProductSort } from '../../api/catalog';

export const DEFAULT_SORT: ProductSort = 'newest';
export const PRODUCT_SORTS: { value: ProductSort; label: string }[] = [
  { value: 'newest', label: 'Newest' },
  { value: 'name', label: 'Name (A to Z)' },
  { value: 'priceAsc', label: 'Price: low to high' },
  { value: 'priceDesc', label: 'Price: high to low' },
];
