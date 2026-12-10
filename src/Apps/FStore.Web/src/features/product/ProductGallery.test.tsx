import { describe, it, expect } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { ProductGallery } from './ProductGallery';
import { PriceTag } from './PriceTag';
import { stockState, LOW_STOCK_THRESHOLD } from './stock';

const main = () => document.querySelector('.detail-image img') as HTMLImageElement | null;

describe('ProductGallery', () => {
  const urls = ['https://i.test/0.png', 'https://i.test/1.png', 'https://i.test/2.png'];

  it('shows thumbnails and switches the main image', () => {
    render(<ProductGallery name="Boot" imageUrls={urls} />);
    expect(main()).toHaveAttribute('src', urls[0]);
    expect(main()).toHaveAttribute('alt', 'Boot (image 1 of 3)');

    const thumbs = within(screen.getByRole('group', { name: 'Product images' })).getAllByRole('button');
    expect(thumbs).toHaveLength(3);
    fireEvent.click(screen.getByRole('button', { name: 'Show image 3 of 3' }));

    expect(main()).toHaveAttribute('src', urls[2]);
    expect(main()).toHaveAttribute('alt', 'Boot (image 3 of 3)');
    expect(screen.getByRole('button', { name: 'Show image 3 of 3' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('has no thumbnail strip for a single image and falls back to imageUrl', () => {
    render(<ProductGallery name="Boot" imageUrl="https://i.test/only.png" />);
    expect(main()).toHaveAttribute('src', 'https://i.test/only.png');
    expect(screen.queryByRole('group', { name: 'Product images' })).toBeNull();
  });

  it('shows the placeholder when the main image is broken, and a working one still loads', () => {
    render(<ProductGallery name="Boot" imageUrls={urls} />);
    fireEvent.error(main()!);
    expect(screen.getByRole('img', { name: /no image/ })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Show image 2 of 3' }));
    expect(main()).toHaveAttribute('src', urls[1]);
  });

  it('shows the placeholder when there are no images', () => {
    render(<ProductGallery name="Boot" />);
    expect(screen.getByRole('img', { name: 'Boot (no image)' })).toBeInTheDocument();
  });
});

describe('PriceTag', () => {
  it('shows only the price when not on sale', () => {
    const { container } = render(<PriceTag price={100} />);
    expect(container.textContent).toBe('$100.00');
    expect(container.querySelector('s')).toBeNull();
  });

  it('shows the sale price and the struck-through regular price', () => {
    const { container } = render(<PriceTag price={100} salePrice={80} />);
    expect(container.querySelector('.price-sale')!.textContent).toContain('$80.00');
    expect(container.querySelector('s')!.textContent).toContain('$100.00');
  });

  it('ignores a sale price that is not below the price', () => {
    const { container } = render(<PriceTag price={100} salePrice={100} />);
    expect(container.querySelector('s')).toBeNull();
  });
});

describe('stockState', () => {
  it('maps quantity to out, low and ok around one threshold', () => {
    expect(stockState(0)).toBe('out');
    expect(stockState(1)).toBe('low');
    expect(stockState(LOW_STOCK_THRESHOLD)).toBe('low');
    expect(stockState(LOW_STOCK_THRESHOLD + 1)).toBe('ok');
  });
});
