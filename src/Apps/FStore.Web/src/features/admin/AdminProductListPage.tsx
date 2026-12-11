import { useState } from "react";
import { Table, Button, Badge, Modal, Alert } from "react-bootstrap";
import { Link } from "react-router-dom";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { getCategories } from "../../api/catalog";
import { http } from "../../api/client";
import { getServerMessage } from "../../api/errors";

import { usePageTitle } from '../../shared/usePageTitle';
import { AdminNav } from './AdminNav';
import { useAuth } from '../auth/AuthContext';
import { useAdminProducts, useCanChangeProduct, useOwnerLabel } from './hooks';

export const AdminProductListPage = () => {
  usePageTitle('Manage products');
  const queryClient = useQueryClient();
  const [showDeleteModal, setShowDeleteModal] = useState(false);
  const [productToDelete, setProductToDelete] = useState<string | null>(null);

  const { isAdmin } = useAuth();
  const canChange = useCanChangeProduct();
  const ownerLabel = useOwnerLabel();
  // Admin: every product. Vendor: only their own (GET /products/mine).
  const { data, isLoading, error } = useAdminProducts();

  const { data: categories } = useQuery({
    queryKey: ['categories'],
    queryFn: () => getCategories(),
  });

  const getCategoryName = (categoryId: string) => {
    const category = categories?.find(c => c.id === categoryId)
    return category?.name || 'Unknown'
  }
  const deleteMutation = useMutation({
    mutationFn: (id: string) => http.delete(`/catalog/api/products/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
      queryClient.invalidateQueries({ queryKey: ['products'] });
      setShowDeleteModal(false);
    }
  });
  const openDelete = (id: string) => {
    deleteMutation.reset();
    setProductToDelete(id);
    setShowDeleteModal(true);
  };

  const confirmDelete = () => {
    if (productToDelete) deleteMutation.mutate(productToDelete);
  };

  if (isLoading) return <div className="py-5">Loading...</div>

  return (
    <div className="py-4">
      <div className="d-flex justify-content-between align-items-center mb-4">
        <h1>Manage Products</h1>
        <Link to="/admin/products/create" className="btn btn-primary">
          <i className="fa-solid fa-plus" aria-hidden="true"></i> Add New Product
        </Link>
      </div>

      <AdminNav />

      {error && <Alert variant="danger">Failed to load products.</Alert>}
      {!error && data && data.items.length === 0 && (
        <p className="text-muted">{isAdmin ? 'There are no products yet.' : 'You have no products yet. Add one to get started.'}</p>
      )}

      <div className="table-panel"><Table hover responsive className="mb-0 align-middle">
        <thead>
          <tr>
            <th>Name</th>
            <th>Category</th>
            <th>Price</th>
            <th>Stock</th>
            {isAdmin && <th>Owner</th>}
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          {data?.items.map((product) => (
            <tr key={product.id}>
              <td>{product.name}</td>
              <td>{getCategoryName(product.categoryId)}</td>
              <td>${product.price.toFixed(2)}</td>
              <td>
                {product.stockQuantity > 0 ? (
                  <Badge bg="success">{product.stockQuantity}</Badge>
                ) : (
                  <Badge bg="danger">Out of Stock</Badge>
                )}
              </td>
              {isAdmin && <td>{ownerLabel(product.ownerId)}</td>}
              <td>
                {canChange(product) && (
                  <>
                    <Link to={`/admin/products/edit/${product.id}`} className="btn btn-sm btn-secondary me-2">
                      Edit
                    </Link>
                    <Button size="sm" variant="outline-danger" onClick={() => openDelete(product.id)}>
                      Delete
                    </Button>
                  </>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </Table></div>
      <Modal show={showDeleteModal} onHide={() => setShowDeleteModal(false)}>
        <Modal.Header closeButton>
          <Modal.Title>Confirm Delete</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {deleteMutation.isError && (
            <Alert variant="danger">{getServerMessage(deleteMutation.error, 'Could not delete the product.')}</Alert>
          )}
          Are you sure you want to delete this product? This action cannot be undone.
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setShowDeleteModal(false)}>Cancel</Button>
          <Button variant="danger" onClick={confirmDelete} disabled={deleteMutation.isPending}>
            {deleteMutation.isPending ? 'Deleting...' : 'Delete'}
          </Button>
        </Modal.Footer>
      </Modal>
    </div>
  );
};