import { useState } from 'react';

interface ProductImageProps {
  src?: string | null;
  alt: string;
  className?: string;
  dimmed?: boolean;
  children?: React.ReactNode;
}

/** Product picture with an icon placeholder when the URL is missing or fails to load. */
export const ProductImage = ({ src, alt, className = '', dimmed, children }: ProductImageProps) => {
  const [failedSrc, setFailedSrc] = useState<string | null>(null);
  const showImage = !!src && failedSrc !== src;

  return (
    <div className={`product-image ${dimmed ? 'dimmed' : ''} ${className}`}>
      {showImage ? (
        <img src={src} alt={alt} loading="lazy" onError={() => setFailedSrc(src)} />
      ) : (
        <i className="fa-regular fa-image placeholder-icon" role="img" aria-label={`${alt} (no image)`}></i>
      )}
      {children}
    </div>
  );
};
