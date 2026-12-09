import { describe, it, expect, beforeEach, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import axios from 'axios';
import { AuthProvider, useAuth } from './AuthContext';
import { getAccessToken, setAccessToken } from '../../api/session';

// header.payload.signature with payload {"sub":"u1","email":"a@b.com","role":"Admin"}
const jwt = `x.${btoa(JSON.stringify({ sub: 'u1', email: 'a@b.com', role: 'Admin', exp: 9999999999 }))}.y`;

const Probe = () => {
  const { userId, email, isAdmin, logout } = useAuth();
  return (
    <div>
      <span data-testid="user">{userId ?? 'none'}</span>
      <span data-testid="email">{email ?? 'none'}</span>
      <span data-testid="admin">{String(isAdmin)}</span>
      <button onClick={() => void logout()}>logout</button>
    </div>
  );
};

describe('AuthProvider', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    setAccessToken(null);
    localStorage.clear();
    sessionStorage.clear();
  });

  it('restores the session through /refresh on mount and shows a loading state first', async () => {
    const post = vi.spyOn(axios, 'post').mockResolvedValue({ data: { accessToken: jwt } });

    render(<AuthProvider><Probe /></AuthProvider>);

    expect(screen.getByRole('status')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('u1'));
    expect(screen.getByTestId('admin')).toHaveTextContent('true');
    expect(post).toHaveBeenCalledTimes(1);
    expect(post.mock.calls[0][0]).toContain('/identity/api/auth/refresh');
    expect(post.mock.calls[0][2]).toMatchObject({ withCredentials: true });
  });

  it('is logged out when the refresh fails', async () => {
    vi.spyOn(axios, 'post').mockRejectedValue(new Error('401'));

    render(<AuthProvider><Probe /></AuthProvider>);

    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('none'));
    expect(getAccessToken()).toBeNull();
  });

  it('never touches web storage', async () => {
    vi.spyOn(axios, 'post').mockResolvedValue({ data: { accessToken: jwt } });
    const setItem = vi.spyOn(Storage.prototype, 'setItem');
    const getItem = vi.spyOn(Storage.prototype, 'getItem');

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('u1'));

    expect(setItem).not.toHaveBeenCalled();
    expect(getItem).not.toHaveBeenCalled();
  });

  it('logout calls the server, then clears the state', async () => {
    const post = vi.spyOn(axios, 'post').mockResolvedValue({ data: { accessToken: jwt } });

    render(<AuthProvider><Probe /></AuthProvider>);
    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('u1'));

    screen.getByText('logout').click();

    await waitFor(() => expect(screen.getByTestId('user')).toHaveTextContent('none'));
    expect(post.mock.calls.at(-1)![0]).toContain('/identity/api/auth/logout');
  });
});
