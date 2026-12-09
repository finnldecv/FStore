import type { Location } from 'react-router-dom';

/** Reads `location.state.from` and returns it only if it is an in-app path, so a redirect can't leave the site. */
export const getReturnPath = (state: unknown): string => {
  const from = (state as { from?: Partial<Location> | string } | null)?.from;
  const path = typeof from === 'string' ? from : from ? `${from.pathname ?? ''}${from.search ?? ''}${from.hash ?? ''}` : '';
  return isLocalPath(path) ? path : '/';
};

const isLocalPath = (path: string) => path.startsWith('/') && !path.startsWith('//') && !path.includes('\\');
