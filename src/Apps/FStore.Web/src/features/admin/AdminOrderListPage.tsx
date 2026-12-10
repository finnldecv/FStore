import { Alert, Card, Pagination, Spinner, Table } from 'react-bootstrap';
import { Link, useSearchParams } from 'react-router-dom';
import { usePageTitle } from '../../shared/usePageTitle';
import { OrderStatusBadge } from '../order/orderStatus';
import { ORDER_STATUSES } from '../order/orderRules';
import { AdminNav } from './AdminNav';
import { useAdminOrders } from './hooks';

export const AdminOrderListPage = () => {
  usePageTitle('Manage orders');
  const [params, setParams] = useSearchParams();
  const status = ORDER_STATUSES.find((s) => s === params.get('status')) ?? '';
  const page = Math.max(1, Number(params.get('page')) || 1);

  const { data, isLoading, error, isPlaceholderData } = useAdminOrders({ status: status || undefined, page });

  const update = (next: { status?: string; page?: number }) => {
    const p = new URLSearchParams(params);
    if (next.status !== undefined) {
      if (next.status) p.set('status', next.status);
      else p.delete('status');
      p.delete('page');
    }
    if (next.page !== undefined) {
      if (next.page > 1) p.set('page', String(next.page));
      else p.delete('page');
    }
    setParams(p);
  };

  return (
    <div className="py-4">
      <h1 className="mb-4">Manage Orders</h1>
      <AdminNav />

      <div className="chip-row mb-4" role="group" aria-label="Order status">
        <button type="button" className={`chip ${status === '' ? 'active' : ''}`} aria-pressed={status === ''} onClick={() => update({ status: '' })}>
          All
        </button>
        {ORDER_STATUSES.map((s) => (
          <button key={s} type="button" className={`chip ${status === s ? 'active' : ''}`} aria-pressed={status === s} onClick={() => update({ status: s })}>
            {s}
          </button>
        ))}
      </div>

      {isLoading && (
        <div className="py-5 text-center"><Spinner animation="border" /></div>
      )}
      {error && <Alert variant="danger">Failed to load orders.</Alert>}

      {data && data.items.length === 0 && <p className="text-muted">No orders match this filter.</p>}

      {data && data.items.length > 0 && (
        <Card>
          <Card.Body className="p-0">
            <Table hover responsive className="mb-0 align-middle">
              <thead>
                <tr>
                  <th>Order</th>
                  <th>Customer</th>
                  <th>Date</th>
                  <th className="text-center">Items</th>
                  <th>Total</th>
                  <th>Status</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {data.items.map((order) => (
                  <tr key={order.id}>
                    <td className="font-monospace">{order.id.split('-')[0]}</td>
                    <td className="font-monospace text-muted">{order.userId.split('-')[0]}</td>
                    <td>{new Date(order.createdAt).toLocaleDateString()}</td>
                    <td className="text-center">{order.itemCount}</td>
                    <td className="fw-bold">${order.totalAmount.toFixed(2)}</td>
                    <td><OrderStatusBadge status={order.status} /></td>
                    <td className="text-end">
                      <Link to={`/admin/orders/${order.id}`} className="btn btn-sm btn-secondary">Open</Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </Table>
          </Card.Body>
        </Card>
      )}

      {data && data.totalPages > 1 && (
        <Pagination className="justify-content-center mt-4">
          <Pagination.Prev disabled={!data.hasPreviousPage} onClick={() => update({ page: page - 1 })} />
          <Pagination.Item active>{data.pageNumber} / {data.totalPages}</Pagination.Item>
          <Pagination.Next disabled={!data.hasNextPage || isPlaceholderData} onClick={() => update({ page: page + 1 })} />
        </Pagination>
      )}
    </div>
  );
};
