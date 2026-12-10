import { describe, it, expect, beforeEach } from 'vitest';
import { render } from '@testing-library/react';
import { usePageTitle } from './usePageTitle';

const Page = ({ title, description }: { title: string; description?: string }) => {
  usePageTitle(title, description);
  return null;
};

const meta = () => document.querySelector<HTMLMetaElement>('meta[name="description"]')!;

describe('usePageTitle', () => {
  beforeEach(() => {
    document.title = 'FStore | Online store';
    document.head.querySelectorAll('meta[name="description"]').forEach((m) => m.remove());
    const m = document.createElement('meta');
    m.name = 'description';
    m.content = 'Default description';
    document.head.appendChild(m);
  });

  it('sets the title and description, and restores both on unmount', () => {
    const { unmount } = render(<Page title="Cart" description="Your items" />);
    expect(document.title).toBe('Cart | FStore');
    expect(meta().content).toBe('Your items');

    unmount();
    expect(document.title).toBe('FStore | Online store');
    expect(meta().content).toBe('Default description');
  });

  it('keeps the default description when none is given', () => {
    render(<Page title="Cart" />);
    expect(meta().content).toBe('Default description');
  });

  it('follows a changing title', () => {
    const { rerender } = render(<Page title="A" />);
    rerender(<Page title="B" />);
    expect(document.title).toBe('B | FStore');
  });
});
