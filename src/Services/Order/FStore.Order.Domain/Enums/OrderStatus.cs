namespace FStore.Order.Domain.Enums;

public enum OrderStatus
{
  Pending = 0,
  Confirmed = 1, // legacy: no longer set by the saga; treated as Paid (existing rows)
  Cancelled = 2,
  Shipped = 3,
  Delivered = 4,
  StockReserved = 5,
  Paid = 6
}