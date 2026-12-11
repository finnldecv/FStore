import { useState } from 'react';
import { Card, Form, Button, Alert } from 'react-bootstrap';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { http } from '../../api/client';
import { useAuth } from './AuthContext';
import { PasswordInput } from './PasswordInput';
import { getReturnPath } from '../../shared/returnPath';

import { usePageTitle } from '../../shared/usePageTitle';

export const LoginPage = () => {
  usePageTitle('Sign in');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const navigate = useNavigate();
  const location = useLocation();
  const { login } = useAuth();
  // A page can send the user here with a short reason, e.g. after their own roles changed.
  const notice = (location.state as { message?: unknown } | null)?.message;

  const handleSubmit = async (e: React.SyntheticEvent) => {
    e.preventDefault();
    setError('');
    try {
      const { data } = await http.post('/identity/api/auth/login', { email, password });
      login(data.accessToken);
      navigate(getReturnPath(location.state), { replace: true });
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
    } catch (err: any) {
      setError(err.response?.data?.error || 'Login failed');
    }
  };

  return (
    <div className="py-5 d-flex justify-content-center">
      <Card className="auth-card">
        <Card.Body className="p-4">
          <h2 className="text-center mb-4">Login</h2>
          {typeof notice === 'string' && notice && <Alert variant="info">{notice}</Alert>}
          {error && <Alert variant="danger">{error}</Alert>}
          <Form onSubmit={handleSubmit}>
            <Form.Group className="mb-3" controlId="email">
              <Form.Label>Email</Form.Label>
              <Form.Control type="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
            </Form.Group>
            <Form.Group className="mb-4" controlId="password">
              <Form.Label>Password</Form.Label>
              <PasswordInput value={password} onChange={setPassword} autoComplete="current-password" />
            </Form.Group>
            <Button type="submit" variant="primary" className="w-100 mb-3 btn-cta">Login</Button>
            <div className="text-center">
              <small>Don't have an account? <Link to="/register">Register</Link></small>
            </div>
          </Form>
        </Card.Body>
      </Card>
    </div>
  );
};