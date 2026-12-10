import { useParams } from "react-router-dom";
import { PageHeader } from "../../shared/PageHeader";
import { useState } from "react";
import { Card, Row, Col, Table, Spinner, Alert, Button } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { cancelOrder, getOrderById } from "../../api/order";
import { OrderStatusBadge } from "./orderStatus";
import { canCancelOrder } from "./orderRules";
import { useAuth } from "../auth/AuthContext";

import { usePageTitle } from '../../shared/usePageTitle';

export const OrderDetailPage = () => {
  usePageTitle('Order details');
  const { id } = useParams<{ id: string }>();
  const queryClient = useQueryClient();
  const { userId } = useAuth();
  const [cancelError, setCancelError] = useState<string | null>(null);

  const { data: order, isLoading, error } = useQuery({
    queryKey: ['order', userId, id],
    queryFn: () => getOrderById(id!),
    enabled: !!id && !!userId,
  })

  const cancelMutation = useMutation({
    mutationFn: () => cancelOrder(id!, 'Cancelled by customer'),
    onSuccess: () => {
      setCancelError(null);
      queryClient.invalidateQueries({ queryKey: ['order', userId, id] });
      queryClient.invalidateQueries({ queryKey: ['orders', userId] });
    },
    onError: () => setCancelError('The order could not be cancelled.'),
  });

  if (isLoading) {
    return (
      <div className="py-5 text-center">
        <Spinner animation="border" />
      </div>
    );
  }

  if (error || !order) {
    return (
      <div className="py-5 text-center">
        <Alert variant="danger">
          Order not found.
        </Alert>
      </div>
    );
  }

  return (
    <div>
      <PageHeader breadcrumb={[{ label: 'Home', to: '/' }, { label: 'Orders', to: '/orders' }, { label: `Order ${order.id.split('-')[0]}` }]} />

      <div className="d-flex justify-content-between align-items-center mb-4">
        <h1>Order Details</h1>
        <OrderStatusBadge status={order.status} className="fs-6 align-self-start" />
      </div>
      {cancelError && <Alert variant="danger">{cancelError}</Alert>}
      {order.status === 'Cancelled' && order.cancellationReason && (
        <Alert variant="secondary">Reason for cancellation: {order.cancellationReason}</Alert>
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
                <span>Order ID</span>
                <span className="font-monospace text-muted" style={{ fontSize: "0.85rem" }}>
                  {order.id.split('-')[0]}
                </span>
              </div>
              <div className="d-flex justify-content-between mb-2">
                <span>Date</span>
                <span>{new Date(order.createdAt).toLocaleDateString()}</span>
              </div>
              <div className="d-flex justify-content-between mb-2">
                <span>Shipping Address</span>
                <span className="text-end ms-3">{order.shippingAddress}</span>
              </div>
              {canCancelOrder(order.status) && (
                <Button
                  variant="outline-danger"
                  className="mt-3 w-100"
                  disabled={cancelMutation.isPending}
                  onClick={() => {
                    if (window.confirm('Cancel this order?')) cancelMutation.mutate();
                  }}
                >
                  {cancelMutation.isPending ? 'Cancelling...' : 'Cancel Order'}
                </Button>
              )}
              <hr />
              <div className="d-flex justify-content-between">
                <strong>Total</strong>
                <strong className="fs-5">${order.totalAmount.toFixed(2)}</strong>
              </div>
            </Card.Body>
          </Card>
        </Col>
      </Row>
    </div>
  );
};