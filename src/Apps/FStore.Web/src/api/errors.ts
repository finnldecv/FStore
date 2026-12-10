import axios from 'axios';

export const getStatusCode = (error: unknown): number | undefined => {
  if (axios.isAxiosError(error)){
    return error.response?.status;
  };
  return undefined
};

export const isNotFound = (error: unknown): boolean =>
  getStatusCode(error) === 404;

/** The message the server put in its problem-details body, or <paramref name="fallback"/> when there is none. */
export const getServerMessage = (error: unknown, fallback: string): string => {
  if (axios.isAxiosError(error)) {
    const data = error.response?.data as { detail?: unknown; error?: unknown } | undefined;
    if (typeof data?.error === 'string' && data.error) return data.error;
    if (typeof data?.detail === 'string' && data.detail) return data.detail;
  }
  return fallback;
};
