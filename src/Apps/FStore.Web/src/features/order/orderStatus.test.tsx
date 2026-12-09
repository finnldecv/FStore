import { describe, it, expect } from 'vitest';
import { render, screen } from '../../test/test-utils';
import { OrderStatusBadge } from './orderStatus';

const STATUSES = ['Pending', 'StockReserved', 'Paid', 'Confirmed', 'Shipped', 'Delivered', 'Cancelled'];

describe('OrderStatusBadge', () => {
  it.each(STATUSES)('renders the %s label', (status) => {
    render(<OrderStatusBadge status={status} />);
    expect(screen.getByText(status)).toBeInTheDocument();
  });

  it('renders an unknown status as plain text', () => {
    render(<OrderStatusBadge status="Mystery" />);
    expect(screen.getByText('Mystery')).toBeInTheDocument();
  });
});
