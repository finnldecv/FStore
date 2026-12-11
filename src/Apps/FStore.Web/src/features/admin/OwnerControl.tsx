import { useState } from 'react';
import { Alert, Button, Card, Form } from 'react-bootstrap';
import { getServerMessage } from '../../api/errors';
import { useAssignProductOwner, useOwnerLabel, useVendorOptions } from './hooks';

interface OwnerControlProps {
  productId: string;
  ownerId?: string | null;
}

/** Admin only. Assign the product to a Vendor, or clear the owner so only Admins manage it. */
export const OwnerControl = ({ productId, ownerId }: OwnerControlProps) => {
  const [currentOwner, setCurrentOwner] = useState<string | null>(ownerId ?? null);
  const [selected, setSelected] = useState('');
  const [message, setMessage] = useState<{ variant: 'success' | 'danger'; text: string } | null>(null);
  const { data: vendors, isLoading } = useVendorOptions();
  const ownerLabel = useOwnerLabel();
  const assign = useAssignProductOwner();

  const run = async (next: string | null) => {
    setMessage(null);
    try {
      const product = await assign.mutateAsync({ id: productId, ownerId: next });
      setCurrentOwner(product?.ownerId ?? null);
      setSelected('');
      setMessage({ variant: 'success', text: next ? 'Owner assigned.' : 'Owner cleared.' });
    } catch (err) {
      setMessage({ variant: 'danger', text: getServerMessage(err, 'Could not change the owner.') });
    }
  };

  return (
    <Card className="mt-4">
      <Card.Body className="p-4">
        <h2 className="h5 mb-3">Owner</h2>
        <p className="mb-3">Current owner: <strong>{ownerLabel(currentOwner)}</strong></p>
        {message && <Alert variant={message.variant}>{message.text}</Alert>}
        <div className="d-flex flex-wrap gap-2 align-items-end">
          <Form.Group controlId="owner-picker" style={{ minWidth: '240px' }}>
            <Form.Label>Assign to a vendor</Form.Label>
            <Form.Select value={selected} onChange={(e) => setSelected(e.target.value)} disabled={assign.isPending || isLoading}>
              <option value="">Select a vendor...</option>
              {vendors?.items.map((v) => (
                <option key={v.id} value={v.id}>{v.displayName || v.email} ({v.email})</option>
              ))}
            </Form.Select>
          </Form.Group>
          <Button variant="primary" disabled={!selected || assign.isPending} onClick={() => run(selected)}>
            Assign owner
          </Button>
          <Button variant="outline-secondary" disabled={!currentOwner || assign.isPending} onClick={() => run(null)}>
            Clear owner
          </Button>
        </div>
      </Card.Body>
    </Card>
  );
};
