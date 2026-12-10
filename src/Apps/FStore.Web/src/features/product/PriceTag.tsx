interface PriceTagProps {
  price: number;
  salePrice?: number | null;
  className?: string;
}

/** The price a shopper pays; on sale, the sale price with the regular price struck through. */
export const PriceTag = ({ price, salePrice, className = '' }: PriceTagProps) => {
  if (salePrice == null || salePrice >= price) {
    return <span className={`price ${className}`}>${price.toFixed(2)}</span>;
  }
  return (
    <span className={`price ${className}`}>
      <span className="price-sale">
        <span className="visually-hidden">Sale price </span>${salePrice.toFixed(2)}
      </span>
      <s className="price-regular">
        <span className="visually-hidden">Regular price </span>${price.toFixed(2)}
      </s>
    </span>
  );
};
