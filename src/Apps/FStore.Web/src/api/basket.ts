import { http } from './client';
import { isNotFound } from './errors';

// The server owns names and prices. The client only ever sends { productId, quantity }.
export interface BasketItem {
  productId: string;
  productName: string;
  price: number;
  quantity: number;
}

export interface Basket {
  userId: string;
  items: BasketItem[];
}

export interface CheckoutRequest {
  shippingAddress: string;
  notes?: string;
}

export const getBasket = async (): Promise<Basket | null> => {
  try {
    const { data } = await http.get<Basket>('/basket/api/basket');
    return data;
  } catch (error) {
    if (isNotFound(error)) return null;
    throw error;
  }
};

/** Sets the quantity of one product. Quantity 0 removes the line. Returns the server-priced basket. */
export const setBasketItem = async (productId: string, quantity: number): Promise<Basket> => {
  const { data } = await http.put<Basket>('/basket/api/basket/items', { productId, quantity });
  return data;
};

/** Adds `quantity` to what is already in the basket for this product. */
export const addToBasket = async (productId: string, quantity: number): Promise<Basket> => {
  const existing = await getBasket();
  const current = existing?.items.find((i) => i.productId === productId)?.quantity ?? 0;
  return setBasketItem(productId, current + quantity);
};

export const clearBasket = async (): Promise<void> => {
  try {
    await http.delete('/basket/api/basket');
  } catch (error) {
    if (isNotFound(error)) return;
    throw error;
  }
};

export const checkoutBasket = async (request: CheckoutRequest): Promise<void> => {
  await http.post('/basket/api/basket/checkout', request);
};
