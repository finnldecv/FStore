/** A user can cancel until the order ships (same rule as the Order domain). */
const CANCELLABLE = new Set(['Pending', 'StockReserved', 'Paid', 'Confirmed']);

export const canCancelOrder = (status: string) => CANCELLABLE.has(status);

/** Statuses an admin can filter by, in lifecycle order. */
export const ORDER_STATUSES = ['Pending', 'StockReserved', 'Paid', 'Shipped', 'Delivered', 'Cancelled'] as const;

/** The one fulfilment step an admin can take from a status (Confirmed is the legacy name for Paid). */
export type AdminOrderAction = 'ship' | 'deliver';

export const adminActionFor = (status: string): AdminOrderAction | null => {
  if (status === 'Paid' || status === 'Confirmed') return 'ship';
  if (status === 'Shipped') return 'deliver';
  return null;
};
