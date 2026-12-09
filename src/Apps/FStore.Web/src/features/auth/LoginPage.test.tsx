import { describe, it, vi, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '../../test/test-utils';
import { LoginPage } from './LoginPage';
import { http } from '../../api/client';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { render as plainRender } from '@testing-library/react';

vi.mock('../../api/client', () => ({
  http: {
    post: vi.fn(),
  }
}));

const mockLogin = vi.fn();
vi.mock('./AuthContext', async (importOriginal) => {
  const actual = await importOriginal<typeof import('./AuthContext')>();
  return {
    ...actual,
    useAuth: () => ({ login: mockLogin }),
  };
});

describe('LoginPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders login form', () => {
    render(<LoginPage />);
    expect(screen.getByLabelText(/Email/i)).toBeInTheDocument();
    expect(screen.getByLabelText(/Password/i)).toBeInTheDocument();
  });

  it('submits the form and calls login on success', async () => {
    vi.mocked(http.post).mockResolvedValueOnce({ data: { accessToken: 'fake-jwt-token' } });

    render(<LoginPage />);

    fireEvent.change(screen.getByLabelText(/Email/i), { target: { value: 'test@test.com' } });
    fireEvent.change(screen.getByLabelText(/Password/i), { target: { value: 'Password123!' } });
    fireEvent.click(screen.getByRole('button', { name: /Login/i }));

    await waitFor(() => {
      expect(http.post).toHaveBeenCalledWith('/identity/api/auth/login', {
        email: 'test@test.com',
        password: 'Password123!',
      });
      expect(mockLogin).toHaveBeenCalledWith('fake-jwt-token');
    });
  });

  it('shows error message on failed login', async () => {
    vi.mocked(http.post).mockRejectedValueOnce({
      response: { data: { error: 'Invalid credentials' } }
    });

    render(<LoginPage />);

    fireEvent.change(screen.getByLabelText(/Email/i), { target: { value: 'bad@test.com' } });
    fireEvent.change(screen.getByLabelText(/Password/i), { target: { value: 'worng' } });
    fireEvent.click(screen.getByRole('button', { name: /Login/i }));

    await waitFor(() => {
      expect(screen.getByText('Invalid credentials')).toBeInTheDocument();
    });
  });

  const signInFrom = async (from: unknown) => {
    vi.mocked(http.post).mockResolvedValueOnce({ data: { accessToken: 't' } });
    plainRender(
      <MemoryRouter initialEntries={[{ pathname: '/login', state: { from } }]}>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/orders" element={<div>orders page</div>} />
          <Route path="/" element={<div>home page</div>} />
        </Routes>
      </MemoryRouter>,
    );
    fireEvent.change(screen.getByLabelText(/Email/i), { target: { value: 'a@b.co' } });
    fireEvent.change(screen.getByLabelText(/Password/i), { target: { value: 'Password123!' } });
    fireEvent.click(screen.getByRole('button', { name: /Login/i }));
  };

  it('returns to the page the user asked for after signing in', async () => {
    await signInFrom({ pathname: '/orders' });
    expect(await screen.findByText('orders page')).toBeInTheDocument();
  });

  it('ignores an external return target', async () => {
    await signInFrom('//evil.example');
    expect(await screen.findByText('home page')).toBeInTheDocument();
  });
});

describe('LoginPage password toggle', () => {
  it('reveals and hides the password', () => {
    render(<LoginPage />);
    const input = screen.getByLabelText(/Password/i);
    expect(input).toHaveAttribute('type', 'password');
    fireEvent.click(screen.getByRole('button', { name: 'Show characters' }));
    expect(input).toHaveAttribute('type', 'text');
    fireEvent.click(screen.getByRole('button', { name: 'Hide characters' }));
    expect(input).toHaveAttribute('type', 'password');
  });
});
