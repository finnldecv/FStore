import { http } from './client';

export interface OrderItem {
  productId: string;
  productName: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

export interface Order {
  id: string;
  userId: string;
  status: string;
  totalAmount: number;
  shippingAddress: string;
  notes?: string;
  createdAt: string;
  items: OrderItem[];
  /** Set only for a cancelled order. */
  cancellationReason?: string | null;
  /** When the status last changed. Null for orders that never changed. */
  updatedAt?: string | null;
}

/** One row of the admin order list. */
export interface OrderSummary {
  id: string;
  userId: string;
  status: string;
  totalAmount: number;
  itemCount: number;
  createdAt: string;
}

export interface PagedOrders {
  items: OrderSummary[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export const getOrderById = async (id: string): Promise<Order> => {
  const { data } = await http.get<Order>(`/order/api/orders/${id}`);
  return data;
};

export const getMyOrders = async (): Promise<Order[]> => {
  const { data } = await http.get<Order[]>('/order/api/orders/mine');
  return data;
};

export const cancelOrder = async (id: string, reason: string): Promise<void> => {
  await http.delete(`/order/api/orders/${id}`, { data: { reason } });
};

/** Admin only. Every order, newest first. */
export const getAdminOrders = async (status: string | undefined, page: number, pageSize = 20): Promise<PagedOrders> => {
  const { data } = await http.get<PagedOrders>('/order/api/orders', {
    params: { ...(status ? { status } : {}), page, pageSize },
  });
  return data;
};

/** Admin only. Paid -> Shipped. A 409 means the order is not in a shippable status (or was already shipped). */
export const shipOrder = async (id: string): Promise<Order> => {
  const { data } = await http.post<Order>(`/order/api/orders/${id}/ship`);
  return data;
};

/** Admin only. Shipped -> Delivered. A 409 means the order is not shipped (or was already delivered). */
export const deliverOrder = async (id: string): Promise<Order> => {
  const { data } = await http.post<Order>(`/order/api/orders/${id}/deliver`);
  return data;
};
