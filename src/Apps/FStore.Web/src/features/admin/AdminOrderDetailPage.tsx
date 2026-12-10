import { useRef } from 'react';
import { Alert, Button, Card, Col, Row, Spinner, Table } from 'react-bootstrap';
import { useParams } from 'react-router-dom';
import { getServerMessage } from '../../api/errors';
import { PageHeader } from '../../shared/PageHeader';
import { usePageTitle } from '../../shared/usePageTitle';
import { OrderStatusBadge } from '../order/orderStatus';
import { adminActionFor } from '../order/orderRules';
import { AdminNav } from './AdminNav';
import { useAdminOrder, useDeliverOrder, useShipOrder } from './hooks';

export const AdminOrderDetailPage = () => {
  usePageTitle('Order details (admin)');
  const { id } = useParams<{ id: string }>();
  const { data: order, isLoading, error } = useAdminOrder(id);
  const ship = useShipOrder();
  const deliver = useDeliverOrder();
  // The mutation's pending flag renders a tick late, so a fast double click needs its own guard: one click, one request.
  const inFlight = useRef(false);

  if (isLoading) {
    return <div className="py-5 text-center"><Spinner animation="border" /></div>;
  }

  if (error || !order) {
    return <div className="py-5"><Alert variant="danger">Order not found.</Alert></div>;
  }

  const action = adminActionFor(order.status);
  const mutation = action === 'ship' ? ship : deliver;
  const actionError = ship.error ?? deliver.error;
  const busy = ship.isPending || deliver.isPending;
  const shortId = order.id.split('-')[0];

  const run = () => {
    if (inFlight.current) return;
    inFlight.current = true;
    ship.reset();
    deliver.reset();
    mutation.mutate(order.id, { onSettled: () => { inFlight.current = false; } });
  };

  return (
    <div>
      <PageHeader
        breadcrumb={[
          { label: 'Home', to: '/' },
          { label: 'Orders (admin)', to: '/admin/orders' },
          { label: `Order ${shortId}` },
        ]}
      />
      <AdminNav />

      <div className="d-flex justify-content-between align-items-center mb-4">
        <h1>Order {shortId}</h1>
        <OrderStatusBadge status={order.status} className="fs-6 align-self-start" />
      </div>

      {actionError && (
        <Alert variant="danger">{getServerMessage(actionError, 'The order could not be updated.')}</Alert>
      )}

      <Row>
        <Col lg={8}>
          <Card className="mb-4">
            <Card.Body className="p-0">
              <Table responsive className="mb-0">
                <thead>
                  <tr>
                    <th>Product</th>
                    <th className="text-center">Qty</th>
                    <th className="text-end">Price</th>
                    <th className="text-end">Total</th>
                  </tr>
                </thead>
                <tbody>
                  {order.items.map((item) => (
                    <tr key={item.productId}>
                      <td>{item.productName}</td>
                      <td className="text-center">{item.quantity}</td>
                      <td className="text-end">${item.unitPrice.toFixed(2)}</td>
                      <td className="text-end fw-bold">${item.lineTotal.toFixed(2)}</td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            </Card.Body>
          </Card>
        </Col>

        <Col lg={4}>
          <Card>
            <Card.Body>
              <h5 className="mb-3">Order Summary</h5>
              <div className="d-flex justify-content-between mb-2">
                <span>Customer</span>
                <span className="font-monospace text-muted" style={{ fontSize: '0.85rem' }}>{order.userId.split('-')[0]}</span>
              </div>
              <div className="d-flex justify-content-between mb-2">
                <span>Placed</span>
                <span>{new Date(order.createdAt).toLocaleString()}</span>
              </div>
              {order.updatedAt && (
                <div className="d-flex justify-content-between mb-2">
                  <span>Status changed</span>
                  <span>{new Date(order.updatedAt).toLocaleString()}</span>
                </div>
              )}
              <div className="d-flex justify-content-between mb-2">
                <span>Shipping Address</span>
                <span className="text-end ms-3">{order.shippingAddress}</span>
              </div>
              {order.notes && (
                <div className="d-flex justify-content-between mb-2">
                  <span>Notes</span>
                  <span className="text-end ms-3">{order.notes}</span>
                </div>
              )}
              {order.status === 'Cancelled' && order.cancellationReason && (
                <div className="d-flex justify-content-between mb-2">
                  <span>Reason</span>
                  <span className="text-end ms-3">{order.cancellationReason}</span>
                </div>
              )}
              <hr />
              <div className="d-flex justify-content-between">
                <strong>Total</strong>
                <strong className="fs-5">${order.totalAmount.toFixed(2)}</strong>
              </div>

              {action && (
                <Button className="mt-3 w-100" disabled={busy} onClick={run}>
                  {action === 'ship'
                    ? (busy ? 'Shipping...' : 'Ship order')
                    : (busy ? 'Updating...' : 'Mark delivered')}
                </Button>
              )}
            </Card.Body>
          </Card>
        </Col>
      </Row>
    </div>
  );
};
