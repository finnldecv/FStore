import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Routes, Route, useLocation } from 'react-router-dom';
import { AxiosError } from 'axios';
import { AdminUsersPage } from './AdminUsersPage';
import { getUsers, lockUser, setUserRoles, unlockUser } from '../../../api/users';
import type { UserSummary } from '../../../api/users';

vi.mock('../../../api/users', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../../api/users')>()),
  getUsers: vi.fn(),
  getUser: vi.fn(),
  setUserRoles: vi.fn(),
  lockUser: vi.fn(),
  unlockUser: vi.fn(),
}));

const logout = vi.fn();
vi.mock('../../auth/AuthContext', () => ({
  useAuth: () => ({ userId: 'ME', email: 'me@x.test', isAdmin: true, isVendor: false, logout }),
}));

const Where = () => {
  const l = useLocation();
  const message = (l.state as { message?: string } | null)?.message ?? '';
  return <div data-testid="where">{l.pathname}{l.search}|{message}</div>;
};

const wrap = (path = '/admin/users') =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/admin/users" element={<><AdminUsersPage /><Where /></>} />
          <Route path="/login" element={<Where />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );

const user = (id: string, over: Partial<UserSummary> = {}): UserSummary => ({
  id, email: `${id.toLowerCase()}@x.test`, displayName: `User ${id}`, roles: ['Customer'], isLocked: false, createdAt: '2026-12-01T10:00:00Z', ...over,
});

const page = (items: UserSummary[], over = {}) => ({
  items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1, hasPreviousPage: false, hasNextPage: false, ...over,
});

const apiError = (status: number, error: string) =>
  new AxiosError('fail', 'ERR', undefined, undefined, { status, data: { error } } as never);

const me = user('ME', { roles: ['Admin', 'Customer'] });

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(getUsers).mockResolvedValue(page([me, user('U1')]));
});

describe('AdminUsersPage list', () => {
  it('renders the users with roles and status', async () => {
    vi.mocked(getUsers).mockResolvedValue(page([me, user('U1', { isLocked: true, roles: ['Vendor'] })]));
    wrap();
    expect(await screen.findByText('me@x.test')).toBeInTheDocument();
    expect(screen.getByText('u1@x.test')).toBeInTheDocument();
    expect(screen.getByText('Locked')).toBeInTheDocument();
    expect(screen.getByText('Active')).toBeInTheDocument();
    expect(within(screen.getByRole('table')).getByText('Vendor')).toBeInTheDocument();
    expect(getUsers).toHaveBeenCalledWith({ search: undefined, role: undefined, page: 1 });
  });

  it('labels every cell so the table can stack into cards on small screens', async () => {
    wrap();
    const table = await screen.findByRole('table');
    expect(table).toHaveClass('table-stack');
    const row = within(table).getByText('u1@x.test').closest('tr')!;
    const labels = Array.from(row.querySelectorAll('td')).map((td) => td.getAttribute('data-label'));
    expect(labels).toEqual(['Name', 'Email', 'Roles', 'Status', 'Created', '']);
  });

  it('shows the empty state', async () => {
    vi.mocked(getUsers).mockResolvedValue(page([], { totalPages: 0 }));
    wrap();
    expect(await screen.findByText('No users match this search.')).toBeInTheDocument();
  });

  it('shows a message for a 403 and a generic one for other errors', async () => {
    vi.mocked(getUsers).mockRejectedValue(apiError(403, 'no'));
    const first = wrap();
    expect(await screen.findByText('You do not have access to manage users.')).toBeInTheDocument();
    first.unmount();

    vi.mocked(getUsers).mockRejectedValue(apiError(500, 'boom'));
    wrap();
    expect(await screen.findByText('Failed to load users.')).toBeInTheDocument();
  });

  it('sends the search term, then the role filter', async () => {
    wrap();
    await screen.findByText('me@x.test');
    fireEvent.change(screen.getByLabelText('Search users'), { target: { value: ' ann ' } });
    fireEvent.click(screen.getByRole('button', { name: 'Search' }));
    await waitFor(() => expect(getUsers).toHaveBeenLastCalledWith({ search: 'ann', role: undefined, page: 1 }));

    fireEvent.change(screen.getByLabelText('Filter by role'), { target: { value: 'Vendor' } });
    await waitFor(() => expect(getUsers).toHaveBeenLastCalledWith({ search: 'ann', role: 'Vendor', page: 1 }));
  });

  it('pages forward', async () => {
    vi.mocked(getUsers).mockResolvedValue(page([me], { totalPages: 2, hasNextPage: true }));
    wrap();
    await screen.findByText('me@x.test');
    fireEvent.click(screen.getByText('Next'));
    await waitFor(() => expect(getUsers).toHaveBeenLastCalledWith({ search: undefined, role: undefined, page: 2 }));
  });
});

describe('role editor', () => {
  it('saves the chosen set with one call and needs a change and at least one role', async () => {
    vi.mocked(setUserRoles).mockResolvedValue({} as never);
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit roles of u1@x.test' }));
    const dialog = await screen.findByRole('dialog');
    const save = within(dialog).getByRole('button', { name: 'Save' });
    expect(save).toBeDisabled();

    fireEvent.click(within(dialog).getByLabelText('Customer'));
    expect(save).toBeDisabled();
    expect(within(dialog).getByText('Choose at least one role.')).toBeInTheDocument();

    fireEvent.click(within(dialog).getByLabelText('Vendor'));
    expect(save).toBeEnabled();
    fireEvent.click(save);

    await waitFor(() => expect(setUserRoles).toHaveBeenCalledWith('U1', ['Vendor']));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(logout).not.toHaveBeenCalled();
  });

  it('shows the server message on a 409 and keeps the editor open', async () => {
    vi.mocked(setUserRoles).mockRejectedValue(apiError(409, 'Cannot remove the last Admin.'));
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit roles of u1@x.test' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByLabelText('Vendor'));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText('Cannot remove the last Admin.')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('on your own row the Admin box is checked and disabled, the others stay editable', async () => {
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit roles of me@x.test' }));
    const dialog = await screen.findByRole('dialog');
    const admin = within(dialog).getByLabelText('Admin');
    expect(admin).toBeChecked();
    expect(admin).toBeDisabled();
    expect(within(dialog).getByLabelText('Customer')).toBeEnabled();
    expect(within(dialog).getByLabelText('Vendor')).toBeEnabled();
  });

  it('signs you out and goes to login after changing your own roles', async () => {
    vi.mocked(setUserRoles).mockResolvedValue({} as never);
    logout.mockResolvedValue(undefined);
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit roles of me@x.test' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByLabelText('Vendor'));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(setUserRoles).toHaveBeenCalledWith('ME', ['Admin', 'Customer', 'Vendor']));
    await waitFor(() => expect(logout).toHaveBeenCalled());
    await waitFor(() => expect(screen.getByTestId('where').textContent).toMatch(/^\/login\|.*signed out/));
  });
});

describe('lock and unlock', () => {
  it('asks for confirmation before locking', async () => {
    vi.mocked(lockUser).mockResolvedValue({} as never);
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Lock u1@x.test' }));
    const dialog = await screen.findByRole('dialog');
    expect(lockUser).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Lock' }));
    await waitFor(() => expect(lockUser).toHaveBeenCalledWith('U1'));
  });

  it('asks for confirmation before unlocking', async () => {
    vi.mocked(getUsers).mockResolvedValue(page([me, user('U1', { isLocked: true })]));
    vi.mocked(unlockUser).mockResolvedValue({} as never);
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Unlock u1@x.test' }));
    const dialog = await screen.findByRole('dialog');
    expect(unlockUser).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Unlock' }));
    await waitFor(() => expect(unlockUser).toHaveBeenCalledWith('U1'));
  });

  it('shows the server message when the lock is refused', async () => {
    vi.mocked(lockUser).mockRejectedValue(apiError(409, 'You cannot lock the last Admin.'));
    wrap();
    fireEvent.click(await screen.findByRole('button', { name: 'Lock u1@x.test' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Lock' }));
    expect(await within(dialog).findByText('You cannot lock the last Admin.')).toBeInTheDocument();
  });

  it('disables Lock on your own row only', async () => {
    wrap();
    expect(await screen.findByRole('button', { name: 'Lock me@x.test' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Lock u1@x.test' })).toBeEnabled();
  });
});
