import { useState } from 'react';
import { Alert, Badge, Button, Card, Form, InputGroup, Modal, Pagination, Spinner, Table } from 'react-bootstrap';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { USER_ROLES } from '../../../api/users';
import type { UserSummary } from '../../../api/users';
import { getServerMessage, getStatusCode } from '../../../api/errors';
import { usePageTitle } from '../../../shared/usePageTitle';
import { useAuth } from '../../auth/AuthContext';
import { AdminNav } from '../AdminNav';
import { useLockUser, useSetUserRoles, useUnlockUser, useUsers } from './hooks';

const SELF_LOCK_TIP = 'You cannot lock your own account.';
const SELF_ADMIN_TIP = 'You cannot remove your own Admin role.';
const ROLES_CHANGED_MESSAGE = 'Your roles changed, so you were signed out. Sign in again to use them.';

const sameSet = (a: string[], b: string[]) => a.length === b.length && a.every((r) => b.includes(r));

export const AdminUsersPage = () => {
  usePageTitle('Manage users');
  const { userId, logout } = useAuth();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const search = params.get('search') ?? '';
  const role = USER_ROLES.find((r) => r === params.get('role')) ?? '';
  const page = Math.max(1, Number(params.get('page')) || 1);
  const [searchInput, setSearchInput] = useState(search);

  const { data, isLoading, error, isPlaceholderData } = useUsers({ search: search || undefined, role: role || undefined, page });

  const [editing, setEditing] = useState<UserSummary | null>(null);
  const [confirming, setConfirming] = useState<{ user: UserSummary; lock: boolean } | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const setRoles = useSetUserRoles();
  const lock = useLockUser();
  const unlock = useUnlockUser();

  const isSelf = (u: UserSummary) => !!userId && u.id.toLowerCase() === userId.toLowerCase();

  const update = (next: { search?: string; role?: string; page?: number }) => {
    const p = new URLSearchParams(params);
    if (next.search !== undefined) {
      if (next.search) p.set('search', next.search);
      else p.delete('search');
      p.delete('page');
    }
    if (next.role !== undefined) {
      if (next.role) p.set('role', next.role);
      else p.delete('role');
      p.delete('page');
    }
    if (next.page !== undefined) {
      if (next.page > 1) p.set('page', String(next.page));
      else p.delete('page');
    }
    setParams(p);
  };

  const saveRoles = async (user: UserSummary, roles: string[]) => {
    setActionError(null);
    try {
      await setRoles.mutateAsync({ id: user.id, roles });
      setEditing(null);
      // The server ended this user's refresh sessions, so the new roles only arrive with a new login.
      if (isSelf(user)) {
        await logout();
        navigate('/login', { replace: true, state: { message: ROLES_CHANGED_MESSAGE } });
      }
    } catch (err) {
      setActionError(getServerMessage(err, 'Could not change the roles.'));
    }
  };

  const confirmLock = async () => {
    if (!confirming) return;
    setActionError(null);
    try {
      await (confirming.lock ? lock : unlock).mutateAsync(confirming.user.id);
      setConfirming(null);
    } catch (err) {
      setActionError(getServerMessage(err, confirming.lock ? 'Could not lock the user.' : 'Could not unlock the user.'));
    }
  };

  const forbidden = getStatusCode(error) === 403;
  const busy = setRoles.isPending || lock.isPending || unlock.isPending;

  return (
    <div className="py-4">
      <h1 className="mb-4">Manage Users</h1>
      <AdminNav />

      <Form
        className="d-flex flex-wrap gap-2 mb-4"
        role="search"
        onSubmit={(e) => {
          e.preventDefault();
          update({ search: searchInput.trim() });
        }}
      >
        <InputGroup style={{ maxWidth: '360px' }}>
          <Form.Control
            type="search"
            aria-label="Search users"
            placeholder="Search by name or email"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
          />
          <Button type="submit" variant="secondary">Search</Button>
        </InputGroup>
        <Form.Select
          aria-label="Filter by role"
          style={{ maxWidth: '200px' }}
          value={role}
          onChange={(e) => update({ role: e.target.value })}
        >
          <option value="">All roles</option>
          {USER_ROLES.map((r) => <option key={r} value={r}>{r}</option>)}
        </Form.Select>
      </Form>

      {isLoading && <div className="py-5 text-center"><Spinner animation="border" /></div>}
      {forbidden && <Alert variant="danger">You do not have access to manage users.</Alert>}
      {error && !forbidden && <Alert variant="danger">Failed to load users.</Alert>}

      {data && data.items.length === 0 && (
        <div className="text-center text-muted py-5">
          <i className="fa-regular fa-user fs-1 mb-3 d-block" aria-hidden="true"></i>
          <p className="mb-0">No users match this search.</p>
        </div>
      )}

      {data && data.items.length > 0 && (
        <Card>
          <Card.Body className="p-0">
            <Table hover className="mb-0 align-middle table-stack">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Email</th>
                  <th>Roles</th>
                  <th>Status</th>
                  <th>Created</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {data.items.map((user) => {
                  const self = isSelf(user);
                  return (
                    <tr key={user.id}>
                      <td data-label="Name"><span>{user.displayName}{self && <span className="text-muted"> (you)</span>}</span></td>
                      <td data-label="Email">{user.email}</td>
                      <td data-label="Roles">
                        <span className="d-inline-flex flex-wrap gap-1 justify-content-end">
                          {user.roles.map((r) => (
                            <Badge key={r} bg={r === 'Admin' ? 'dark' : 'secondary'}>{r}</Badge>
                          ))}
                        </span>
                      </td>
                      <td data-label="Status">
                        {user.isLocked ? <Badge bg="danger">Locked</Badge> : <Badge bg="success">Active</Badge>}
                      </td>
                      <td data-label="Created">{new Date(user.createdAt).toLocaleDateString()}</td>
                      <td data-label="" className="text-nowrap">
                        <Button
                          size="sm"
                          variant="secondary"
                          className="me-2"
                          aria-label={`Edit roles of ${user.email}`}
                          onClick={() => { setActionError(null); setEditing(user); }}
                        >
                          Edit roles
                        </Button>
                        {user.isLocked ? (
                          <Button
                            size="sm"
                            variant="outline-secondary"
                            aria-label={`Unlock ${user.email}`}
                            onClick={() => { setActionError(null); setConfirming({ user, lock: false }); }}
                          >
                            Unlock
                          </Button>
                        ) : (
                          <span title={self ? SELF_LOCK_TIP : undefined}>
                            <Button
                              size="sm"
                              variant="outline-danger"
                              aria-label={`Lock ${user.email}`}
                              disabled={self}
                              onClick={() => { setActionError(null); setConfirming({ user, lock: true }); }}
                            >
                              Lock
                            </Button>
                          </span>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </Table>
          </Card.Body>
        </Card>
      )}

      {data && data.totalPages > 1 && (
        <Pagination className="justify-content-center mt-4">
          <Pagination.Prev disabled={!data.hasPreviousPage} onClick={() => update({ page: page - 1 })} />
          <Pagination.Item active>{data.pageNumber} / {data.totalPages}</Pagination.Item>
          <Pagination.Next disabled={!data.hasNextPage || isPlaceholderData} onClick={() => update({ page: page + 1 })} />
        </Pagination>
      )}

      {editing && (
        <RoleEditor
          key={editing.id}
          user={editing}
          self={isSelf(editing)}
          saving={setRoles.isPending}
          error={actionError}
          onSave={(roles) => saveRoles(editing, roles)}
          onClose={() => setEditing(null)}
        />
      )}

      <Modal show={!!confirming} onHide={() => !busy && setConfirming(null)}>
        <Modal.Header closeButton>
          <Modal.Title>{confirming?.lock ? 'Lock user' : 'Unlock user'}</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {actionError && <Alert variant="danger">{actionError}</Alert>}
          {confirming?.lock
            ? `Lock ${confirming.user.email}? They are signed out and cannot sign in until you unlock them.`
            : `Unlock ${confirming?.user.email}? They can sign in again.`}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setConfirming(null)} disabled={busy}>Cancel</Button>
          <Button variant={confirming?.lock ? 'danger' : 'primary'} onClick={confirmLock} disabled={busy}>
            {confirming?.lock ? 'Lock' : 'Unlock'}
          </Button>
        </Modal.Footer>
      </Modal>
    </div>
  );
};

interface RoleEditorProps {
  user: UserSummary;
  self: boolean;
  saving: boolean;
  error: string | null;
  onSave: (roles: string[]) => void;
  onClose: () => void;
}

/** One modal, one PUT: the checked boxes are the user's whole role set. */
const RoleEditor = ({ user, self, saving, error, onSave, onClose }: RoleEditorProps) => {
  const [selected, setSelected] = useState<string[]>(user.roles);
  const changed = !sameSet(selected, user.roles);
  const toggle = (r: string) => setSelected((s) => (s.includes(r) ? s.filter((x) => x !== r) : [...s, r]));

  return (
    <Modal show onHide={() => !saving && onClose()}>
      <Modal.Header closeButton>
        <Modal.Title>Edit roles</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <p className="text-muted">{user.email}</p>
        {error && <Alert variant="danger">{error}</Alert>}
        {self && (
          <p className="small text-muted">
            Saving a change to your own roles signs you out, so the new roles apply when you sign in again.
          </p>
        )}
        {USER_ROLES.map((r) => {
          const lockedOn = self && r === 'Admin';
          return (
            <span key={r} title={lockedOn ? SELF_ADMIN_TIP : undefined} className="d-block">
              <Form.Check
                id={`role-${r}`}
                type="checkbox"
                label={r}
                checked={lockedOn || selected.includes(r)}
                disabled={lockedOn || saving}
                onChange={() => toggle(r)}
              />
            </span>
          );
        })}
        {selected.length === 0 && <p className="small text-danger mt-2 mb-0">Choose at least one role.</p>}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onClose} disabled={saving}>Cancel</Button>
        <Button variant="primary" onClick={() => onSave(selected)} disabled={saving || !changed || selected.length === 0}>
          {saving ? 'Saving...' : 'Save'}
        </Button>
      </Modal.Footer>
    </Modal>
  );
};
