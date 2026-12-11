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
  /** The owning user's id. Only an Admin's token gets it from the list and detail; `mine` always has it. */
  ownerId?: string | null;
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

/** Vendor or Admin. The caller's own products, newest first; the server caps the page size at 50. */
export const getMyProducts = async (pageNumber: number = 1, pageSize: number = 50): Promise<PagedResult<Product>> => {
  const params = new URLSearchParams();
  params.append('pageNumber', pageNumber.toString());
  params.append('pageSize', pageSize.toString());
  const { data } = await http.get<PagedResult<Product>>('/catalog/api/products/mine', { params });
  return data;
};

/** Admin only. `null` clears the owner. */
export const assignProductOwner = async (id: string, ownerId: string | null): Promise<Product> => {
  const { data } = await http.put<Product>(`/catalog/api/products/${id}/owner`, { ownerId });
  return data;
};

export const getCategories =async (): Promise<Category[]> => {
  const { data } = await http.get<Category[]>('/catalog/api/categories');
  return data;
};

export const getCategoryById = async (id: string): Promise<Category> => {
  const { data } = await http.get<Category>(`/catalog/api/categories/${id}`);
  return data;
};