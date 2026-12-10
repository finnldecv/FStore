/** At or below this many units (and above zero) the product page shows "Only N left". */
export const LOW_STOCK_THRESHOLD = 5;

export type StockState = 'out' | 'low' | 'ok';

/** Advisory only: Catalog still reserves stock at checkout and can reject. */
export const stockState = (quantity: number): StockState =>
  quantity <= 0 ? 'out' : quantity <= LOW_STOCK_THRESHOLD ? 'low' : 'ok';
