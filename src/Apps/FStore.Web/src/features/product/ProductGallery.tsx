import { useState } from 'react';
import { ProductImage } from './ProductImage';

interface ProductGalleryProps {
  name: string;
  imageUrls?: string[];
  imageUrl?: string | null;
  dimmed?: boolean;
  children?: React.ReactNode;
}

/** One large image and, with more than one image, a strip of thumbnails. A broken image shows the placeholder. */
export const ProductGallery = ({ name, imageUrls, imageUrl, dimmed, children }: ProductGalleryProps) => {
  const urls = imageUrls && imageUrls.length > 0 ? imageUrls : imageUrl ? [imageUrl] : [];
  const [selected, setSelected] = useState(0);
  const index = Math.min(selected, Math.max(urls.length - 1, 0));
  const label = urls.length > 1 ? `${name} (image ${index + 1} of ${urls.length})` : name;

  return (
    <div>
      <ProductImage key={urls[index] ?? 'none'} src={urls[index]} alt={label} className="detail-image" dimmed={dimmed}>
        {children}
      </ProductImage>
      {urls.length > 1 && (
        <div className="gallery-thumbs" role="group" aria-label="Product images">
          {urls.map((url, i) => (
            <button
              key={`${i}-${url}`}
              type="button"
              className="gallery-thumb"
              aria-label={`Show image ${i + 1} of ${urls.length}`}
              aria-pressed={i === index}
              onClick={() => setSelected(i)}
            >
              <ProductImage src={url} alt="" />
            </button>
          ))}
        </div>
      )}
    </div>
  );
};
