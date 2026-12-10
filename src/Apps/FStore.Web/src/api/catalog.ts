import { http } from './client';

export interface Product {
  id: string;
  name: string;
  description: string;
  price: number;
  currency: string;
  stockQuantity: number;
  categoryId: string;
  imageUrl?: string | null;
  /** What the shopper pays when set; always below `price`. */
  salePrice?: number | null;
  /** Every image, primary first. */
  imageUrls?: string[];
  createdAt?: string;
}

export type ProductSort = 'newest' | 'name' | 'priceAsc' | 'priceDesc';

export interface Category {
  id: string;
  name: string;
  productCount: number;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export const getProducts = async (
  searchTerm?: string,
  categoryId?: string,
  minPrice?: number,
  maxPrice?: number,
  pageNumber: number = 1,
  pageSize: number = 12,
  sortBy: ProductSort = 'newest'
): Promise<PagedResult<Product>> => {
  const params = new URLSearchParams();
  if (searchTerm) params.append('search', searchTerm)
  if (categoryId) params.append('categoryId', categoryId);
  if (minPrice != undefined) params.append('minPrice', minPrice.toString());
  if (maxPrice != undefined) params.append('maxPrice', maxPrice.toString());
  params.append('pageNumber', pageNumber.toString());
  params.append('pageSize', pageSize.toString());
  params.append('sortBy', sortBy);

  const { data } = await http.get<PagedResult<Product>>('/catalog/api/products', { params });
  return data;
};

export const getProductById = async (id: string): Promise<Product> => {
  const { data } = await http.get<Product>(`/catalog/api/products/${id}`);
  return data;
};

export const getCategories = async (): Promise<Category[]> => {
  const { data } = await http.get<Category[]>('/catalog/api/categories');
  return data;
};

export const getCategoryById = async (id: string): Promise<Category> => {
  const { data } = await http.get<Category>(`/catalog/api/categories/${id}`);
  return data;
};