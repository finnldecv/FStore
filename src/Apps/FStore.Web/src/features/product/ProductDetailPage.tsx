import { useState } from "react";
import { useParams, Link } from 'react-router-dom';
import { Row, Col, Button, Alert, Spinner, Badge } from 'react-bootstrap';
import { useQuery } from "@tanstack/react-query";
import { getCategoryById, getProductById } from "../../api/catalog";
import { useAddToBasket } from "../cart/hooks";
import { PageHeader } from "../../shared/PageHeader";
import { ProductGallery } from "./ProductGallery";
import { PriceTag } from "./PriceTag";
import { stockState } from "./stock";
import { usePageTitle } from "../../shared/usePageTitle";

export const ProductDetailPage = () => {
  const { id } = useParams<{ id: string }>();
  const [quantity, setQuantity] = useState(1);
  const [added, setAdded] = useState(false);
  const addToBasket = useAddToBasket();

  const { data: product, isLoading, error } = useQuery({
    queryKey: ['product', id],
    queryFn: () => getProductById(id!),
    enabled: !!id
  });

  const { data: category } = useQuery({
    queryKey: ['category', product?.categoryId],
    queryFn: () => getCategoryById(product!.categoryId),
    enabled: !!product?.categoryId,
  });

  usePageTitle(
    product?.name ?? 'Product',
    product ? product.description.slice(0, 150) : undefined,
  );

  const handleAddToCard = () => {
    if (!product) return;

    addToBasket.mutate(
      { productId: product.id, quantity },
      {
        onSuccess: () => {
          setAdded(true);
          setTimeout(() => setAdded(false), 2000)
        },
      }
    );
  };

  if (isLoading) {
    return (
      <div className="py-5 text-center">
        <Spinner animation="border" />
      </div>
    );
  }

  if (error || !product) {
    return (
      <div className="py-5">
        <Alert variant="danger">
          Product not found. <Link to="/">Back to products</Link>
        </Alert>
      </div>
    );
  }

  const stock = stockState(product.stockQuantity);
  const inStock = stock !== 'out';

  return (
    <div>
      <PageHeader
        breadcrumb={[
          { label: 'Home', to: '/' },
          ...(category ? [{ label: category.name, to: '/' }] : []),
          { label: product.name },
        ]}
      />

      <Row className="g-4">
        <Col md={6}>
          <ProductGallery name={product.name} imageUrls={product.imageUrls} imageUrl={product.imageUrl} dimmed={!inStock} />
        </Col>

        <Col md={6}>
          {category && <Badge bg="light" text="dark" className="mb-2">{category.name}</Badge>}

          <h1>{product.name}</h1>

          <p className="text-muted">{product.description}</p>

          <p className="fs-3 fw-bold mb-2"><PriceTag price={product.price} salePrice={product.salePrice} /></p>

          <p className="mb-3">
            {stock === 'out' && <Badge bg="secondary">Out of stock</Badge>}
            {stock === 'low' && <span className="stock-hint" role="status">Only {product.stockQuantity} left</span>}
          </p>

          {added && (
            <Alert variant="success" className="py-2" role="status">Added to cart</Alert>
          )}

          <div className="mb-3">
            <label className="form-label" htmlFor="quantity-value">Quantity</label>
            <div>
              <div className="stepper">
                <button type="button" aria-label="Decrease quantity" disabled={!inStock || quantity <= 1}
                  onClick={() => setQuantity((q) => Math.max(1, q - 1))}>
                  <i className="fa-solid fa-minus" aria-hidden="true"></i>
                </button>
                <span id="quantity-value" className="stepper-value" aria-live="polite">{quantity}</span>
                <button type="button" aria-label="Increase quantity" disabled={!inStock || quantity >= product.stockQuantity}
                  onClick={() => setQuantity((q) => Math.min(product.stockQuantity, q + 1))}>
                  <i className="fa-solid fa-plus" aria-hidden="true"></i>
                </button>
              </div>
            </div>
          </div>

          <div className="d-flex flex-wrap gap-2">
            <Button variant="primary" size="lg" className="btn-cta" onClick={handleAddToCard} disabled={!inStock || addToBasket.isPending}>
              <i className="fa-solid fa-bag-shopping me-2" aria-hidden="true"></i>
              {addToBasket.isPending ? 'Adding...' : 'Add to Cart'}
            </Button>

            <Button
              // eslint-disable-next-line @typescript-eslint/no-explicit-any
              as={Link as any}
              to="/cart"
              variant="secondary"
              size="lg"
              className="btn-cta"
            >
              View Cart
            </Button>
          </div>
        </Col>
      </Row>
    </div>
  );
}
