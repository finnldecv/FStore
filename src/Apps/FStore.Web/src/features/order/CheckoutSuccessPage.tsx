import { Button, Card } from 'react-bootstrap';
import { Link } from 'react-router-dom';

import { usePageTitle } from '../../shared/usePageTitle';

export const CheckoutSuccessPage = () => {
  usePageTitle('Order placed');
  return (
    <div className="py-5 text-center">
      <Card className="mx-auto" style={{ maxWidth: '600px' }}>
        <Card.Body className="p-5">
          <div className="success-mark"><i className="fa-solid fa-circle-check" aria-hidden="true"></i></div>
          <h1 className="mt-3 text-success">Order Placed!</h1>
          <p className="text-muted mb-4">
            Thank you for your purchase. We have received your order and are processing it now.
          </p>
          <p className="mb-4">
            You will receive an email confirmation shortly.
          </p>

          <Button
            // eslint-disable-next-line @typescript-eslint/no-explicit-any
            as={Link as any}
            to="/" variant="primary"
            size="lg">
            Continue Shopping
          </Button>
          <div className="mt-3"><Link to="/orders">View your orders</Link></div>
        </Card.Body>
      </Card>
    </div>
  );
};