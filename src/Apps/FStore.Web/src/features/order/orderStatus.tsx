import { Badge } from 'react-bootstrap';

/** Bootstrap variants from context/ui-context.md, themed to the design tokens in styles/badges.css. */
const STATUS_VARIANTS: Record<string, string> = {
  Pending: 'secondary',
  StockReserved: 'info',
  Paid: 'success',
  Confirmed: 'success',
  Shipped: 'primary',
  Delivered: 'dark',
  Cancelled: 'danger',
};

export const OrderStatusBadge = ({ status, className }: { status: string; className?: string }) => (
  <Badge bg={STATUS_VARIANTS[status] ?? 'secondary'} className={className}>
    {status}
  </Badge>
);
