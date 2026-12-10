import { useEffect } from 'react';

const SITE = 'FStore';

const descriptionMeta = (): HTMLMetaElement => {
  let meta = document.querySelector<HTMLMetaElement>('meta[name="description"]');
  if (!meta) {
    meta = document.createElement('meta');
    meta.name = 'description';
    document.head.appendChild(meta);
  }
  return meta;
};

/**
 * Sets `document.title` to "<title> | FStore" and, when given, the meta description.
 * The previous values come back on unmount.
 */
export const usePageTitle = (title: string, description?: string) => {
  useEffect(() => {
    const meta = descriptionMeta();
    const previousTitle = document.title;
    const previousDescription = meta.content;

    document.title = title ? `${title} | ${SITE}` : SITE;
    if (description) meta.content = description;

    return () => {
      document.title = previousTitle;
      meta.content = previousDescription;
    };
  }, [title, description]);
};
