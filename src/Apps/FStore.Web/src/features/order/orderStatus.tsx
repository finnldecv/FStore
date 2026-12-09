import { Badge } from 'react-bootstrap';

/** Bootstrap variants from context/ui-context.md. */
const VARIANTS: Record<string, string> = {
  Pending: 'secondary',
  StockReserved: 'info',
  Paid: 'success',
  Confirmed: 'success',
  Shipped: 'primary',
  Delivered: 'dark',
  Cancelled: 'danger',
};

export const OrderStatusBadge = ({ status, className }: { status: string; className?: string }) => (
  <Badge bg={VARIANTS[status] ?? 'secondary'} pill className={className}>
    {status}
  </Badge>
);
