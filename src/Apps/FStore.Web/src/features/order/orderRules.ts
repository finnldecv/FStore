/** A user can cancel until the order ships (same rule as the Order domain). */
const CANCELLABLE = new Set(['Pending', 'StockReserved', 'Paid', 'Confirmed']);

export const canCancelOrder = (status: string) => CANCELLABLE.has(status);
