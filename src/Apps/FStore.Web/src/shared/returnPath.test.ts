import { describe, it, expect } from 'vitest';
import { getReturnPath } from './returnPath';

describe('getReturnPath', () => {
  it('returns the in-app path with its query string', () => {
    expect(getReturnPath({ from: { pathname: '/orders', search: '?page=2' } })).toBe('/orders?page=2');
  });
  it('defaults to /', () => {
    expect(getReturnPath(null)).toBe('/');
    expect(getReturnPath({})).toBe('/');
  });
  it.each(['//evil.example', 'https://evil.example', '/\\evil.example', 'orders'])('rejects %s', (path) => {
    expect(getReturnPath({ from: path })).toBe('/');
    expect(getReturnPath({ from: { pathname: path } })).toBe('/');
  });
});
