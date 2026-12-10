import { Badge } from 'react-bootstrap';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import type { Product } from '../../api/catalog';
import { useAddToBasket } from '../cart/hooks';
import { getCategoryById } from '../../api/catalog';
import { ProductImage } from './ProductImage';
import { PriceTag } from './PriceTag';

interface ProductCardProps {
  product: Product
}

export const ProductCard = ({ product }: ProductCardProps) => {
  const addToBasket = useAddToBasket();

  const handleAddToCard = () => {
    addToBasket.mutate({ productId: product.id, quantity: 1 });
  };

  const { data: category, isLoading } = useQuery({
    queryKey: ['category', product.categoryId],
    queryFn: () => getCategoryById(product.categoryId),
    enabled: !!product.categoryId
  });

  const inStock = product.stockQuantity > 0;

  return (
    <article className="product-card">
      <div className="position-relative">
        <Link to={`/products/${product.id}`} className="product-link" aria-label={product.name}>
          <ProductImage src={product.imageUrl} alt={product.name} dimmed={!inStock}>
            {!inStock && <Badge bg="secondary" className="stock-badge">Out of stock</Badge>}
          </ProductImage>
        </Link>
        <button
          type="button"
          className="btn-icon btn-icon-filled btn-icon-round add-btn"
          aria-label={`Add ${product.name} to cart`}
          onClick={handleAddToCard}
          disabled={!inStock || addToBasket.isPending}
        >
          {addToBasket.isPending
            ? <span className="spinner-border spinner-border-sm" aria-hidden="true"></span>
            : <i className="fa-solid fa-plus" aria-hidden="true"></i>}
        </button>
      </div>
      <Link to={`/products/${product.id}`} className="product-link">
        <h3 className="product-name">{product.name}</h3>
        <div className="product-category">{isLoading ? 'Loading...' : category?.name}</div>
        <div className="fs-5 fw-bold mt-1"><PriceTag price={product.price} salePrice={product.salePrice} /></div>
      </Link>
    </article>
  );
};
