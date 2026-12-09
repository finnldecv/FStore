import { useState } from 'react';
import { Form, Button, Card, Row, Col, Alert, Spinner } from 'react-bootstrap';
import { useNavigate, useParams, Link } from 'react-router-dom';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import type { Product } from '../../api/catalog';
import { getCategories, getProductById } from '../../api/catalog';
import { http } from '../../api/client';
import { ProductImage } from '../product/ProductImage';
import { PageHeader } from '../../shared/PageHeader';

const validateProduct = (p: { name: string; price: number; stockQuantity: number; categoryId: string }) => {
  if (!p.name.trim()) return 'Product name is required.';
  if (!p.categoryId) return 'Select a category.';
  if (!(Number(p.price) > 0)) return 'Price must be greater than 0.';
  if (!(Number(p.stockQuantity) >= 0)) return 'Stock cannot be negative.';
  return null;
};

export const ProductFormPage = () => {
  const { id } = useParams<{ id: string }>();
  const { data: existingProduct, isLoading } = useQuery({
    queryKey: ['product', id],
    queryFn: () => getProductById(id!),
    enabled: !!id,
  });

  if (id && isLoading) {
    return <div className="py-5 text-center"><Spinner animation="border" /></div>;
  }

  // The form state is initialised once, so it must only mount after the product has loaded.
  return <ProductForm key={existingProduct?.id ?? 'new'} id={id} existingProduct={existingProduct} />;
};

const ProductForm = ({ id, existingProduct }: { id?: string; existingProduct?: Product }) => {
  const isEditMode = !!id;
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const [formData, setFormData] = useState(() => {
    if (existingProduct) {
      return {
        name: existingProduct.name,
        description: existingProduct.description,
        price: existingProduct.price,
        stockQuantity: existingProduct.stockQuantity,
        categoryId: existingProduct.categoryId,
        imageUrl: existingProduct.imageUrl ?? '',
      };
    }
    return {
      name: '',
      description: '',
      price: 0,
      stockQuantity: 0,
      categoryId: '',
      imageUrl: '',
    };
  });
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const { data: categories } = useQuery({
    queryKey: ['categories'],
    queryFn: getCategories,
  });

  const mutation = useMutation({
    mutationFn: async () => {
      const payload = {
        name: formData.name,
        description: formData.description,
        price: Number(formData.price),
        stockQuantity: Number(formData.stockQuantity),
        categoryId: formData.categoryId,
        imageUrl: formData.imageUrl.trim(),
      };

      if (isEditMode) {
        await http.put(`/catalog/api/products/${id}`, { id, ...payload });
      } else {
        await http.post('/catalog/api/products', payload);
      }
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
      queryClient.invalidateQueries({ queryKey: ['products'] });
      navigate('/admin/products');
    },
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    onError: (err: any) => {
      const data = err.response?.data;
      const fieldErrors: string[] = data?.errors ? Object.values(data.errors).flat().map(String) : [];
      setErrorMsg(fieldErrors.length ? fieldErrors.join(' ') : data?.error || 'Failed to save product.');
    },
  });

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMsg(null);
    const validationError = validateProduct(formData);
    if (validationError) {
      setErrorMsg(validationError);
      return;
    }
    mutation.mutate();
  };

  return (
    <div className="py-4" style={{ maxWidth: '800px' }}>
      <PageHeader breadcrumb={[{ label: 'Home', to: '/' }, { label: 'Products', to: '/admin/products' }, { label: isEditMode ? 'Edit' : 'New' }]} />

      <Card>
        <Card.Body className="p-4">
          <h2 className="mb-4">{isEditMode ? 'Edit Product' : 'Create New Product'}</h2>

          {errorMsg && <Alert variant="danger">{errorMsg}</Alert>}

          <Form onSubmit={handleSubmit}>
            <Row>
              <Col md={8}>
                <Form.Group className="mb-3" controlId="product-name">
                  <Form.Label>Product Name</Form.Label>
                  <Form.Control
                    type="text"
                    required
                    value={formData.name}
                    onChange={(e) => setFormData({ ...formData, name: e.target.value })}
                  />
                </Form.Group>
              </Col>
              <Col md={4}>
                <Form.Group className="mb-3" controlId="product-category">
                  <Form.Label>Category</Form.Label>
                  <Form.Select
                    required
                    value={formData.categoryId}
                    onChange={(e) => setFormData({ ...formData, categoryId: e.target.value })}
                  >
                    <option value="">Select a category...</option>
                    {categories?.map((cat) => (
                      <option key={cat.id} value={cat.id}>{cat.name}</option>
                    ))}
                  </Form.Select>
                </Form.Group>
              </Col>
            </Row>

            <Form.Group className="mb-3" controlId="product-description">
              <Form.Label>Description</Form.Label>
              <Form.Control
                as="textarea"
                rows={3}
                required
                value={formData.description}
                onChange={(e) => setFormData({ ...formData, description: e.target.value })}
              />
            </Form.Group>

            <Form.Group className="mb-3" controlId="product-image-url">
              <Form.Label>Image URL (optional)</Form.Label>
              <Form.Control
                type="url"
                placeholder="https://..."
                value={formData.imageUrl}
                onChange={(e) => setFormData({ ...formData, imageUrl: e.target.value })}
              />
              <Form.Text className="text-muted">Paste a link to a picture. Upload is not supported yet.</Form.Text>
            </Form.Group>
            {formData.imageUrl.trim() && (
              <div className="mb-3" style={{ maxWidth: '240px' }}>
                <ProductImage key={formData.imageUrl.trim()} src={formData.imageUrl.trim()} alt="Image preview" />
              </div>
            )}

            <Row>
              <Col md={6}>
                <Form.Group className="mb-4" controlId="product-price">
                  <Form.Label>Price ($)</Form.Label>
                  <Form.Control
                    type="number"
                    step="0.01"
                    min="0.01"
                    required
                    value={formData.price}
                    onChange={(e) => setFormData({ ...formData, price: parseFloat(e.target.value) || 0 })}
                  />
                </Form.Group>
              </Col>
              <Col md={6}>
                <Form.Group className="mb-4" controlId="product-stock">
                  <Form.Label>Stock Quantity</Form.Label>
                  <Form.Control
                    type="number"
                    min="0"
                    required
                    value={formData.stockQuantity}
                    onChange={(e) => setFormData({ ...formData, stockQuantity: parseInt(e.target.value) || 0 })}
                  />
                </Form.Group>
              </Col>
            </Row>

            <div className="d-flex justify-content-end gap-2">
              <Button
                // eslint-disable-next-line @typescript-eslint/no-explicit-any
                as={Link as any}
                to="/admin/products"
                variant="secondary"
                disabled={mutation.isPending}
              >
                Cancel
              </Button>
              <Button type="submit" variant="primary" disabled={mutation.isPending}>
                {mutation.isPending ? 'Saving...' : isEditMode ? 'Save Changes' : 'Create Product'}
              </Button>
            </div>
          </Form>
        </Card.Body>
      </Card>
    </div>
  );
};