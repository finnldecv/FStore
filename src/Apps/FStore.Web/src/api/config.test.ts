import { describe, it, expect } from 'vitest';
import { resolveApiBaseUrl } from './config';

describe('resolveApiBaseUrl', () => {
  it('prefers the runtime value', () => {
    expect(resolveApiBaseUrl('https://api.example.com', 'http://build')).toBe('https://api.example.com');
  });
  it('falls back to the build-time value', () => {
    expect(resolveApiBaseUrl(undefined, 'http://build')).toBe('http://build');
    expect(resolveApiBaseUrl('  ', 'http://build')).toBe('http://build');
  });
  it('falls back to localhost', () => {
    expect(resolveApiBaseUrl(undefined, undefined)).toBe('http://localhost:5000');
  });
});
