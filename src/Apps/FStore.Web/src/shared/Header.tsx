import { useState } from 'react';
import { Navbar, Nav, Container, Dropdown } from 'react-bootstrap';
import { Link, NavLink, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { getBasket } from '../api/basket';
import { useAuth } from '../features/auth/AuthContext';

export const Header = () => {
  const { userId, email, isAdmin, isVendor, logout } = useAuth();
  // UX only: the server enforces every rule.
  const canManageProducts = !!isAdmin || !!isVendor;
  const navigate = useNavigate();
  const [expanded, setExpanded] = useState(false);
  const close = () => setExpanded(false);

  const { data: basket } = useQuery({
    queryKey: ['basket', userId],
    queryFn: () => getBasket(),
    enabled: !!userId,
  });

  const itemCount = basket?.items.reduce((sum, item) => sum + item.quantity, 0) ?? 0;

  const handleLogout = async () => {
    close();
    await logout();
    navigate('/login');
  };

  return (
    <header className="site-header">
      <Navbar expand="lg" expanded={expanded} onToggle={setExpanded} className="bg-transparent">
        <Container className="page-container">
          <Navbar.Brand as={Link} to="/" className="brand" onClick={close}>
            <i className="fa-solid fa-shop" aria-hidden="true"></i> FStore
          </Navbar.Brand>

          <Navbar.Toggle aria-controls="main-nav" aria-label="Toggle navigation" />

          <Navbar.Collapse id="main-nav">
            <Nav className="nav-main me-auto">
              <Nav.Link as={NavLink} to="/" end onClick={close}>Shop</Nav.Link>
              {userId && <Nav.Link as={NavLink} to="/orders" onClick={close}>Orders</Nav.Link>}
              {canManageProducts && <Nav.Link as={NavLink} to="/admin/products" onClick={close}>Manage products</Nav.Link>}
              {isAdmin && <Nav.Link as={NavLink} to="/admin/orders" onClick={close}>Manage orders</Nav.Link>}
              {isAdmin && <Nav.Link as={NavLink} to="/admin/users" onClick={close}>Manage users</Nav.Link>}
            </Nav>

            <div className="header-actions">
              {userId ? (
                <>
                  <Link to="/cart" className="btn-icon cart-link text-decoration-none" aria-label={`Cart${itemCount > 0 ? `, ${itemCount} items` : ''}`} onClick={close}>
                    <i className="fa-solid fa-bag-shopping" aria-hidden="true"></i>
                    {itemCount > 0 && <span className="count-dot" aria-hidden="true">{itemCount}</span>}
                  </Link>
                  <Dropdown align="end">
                    <Dropdown.Toggle as="button" className="btn-icon" aria-label="Account menu" id="account-menu">
                      <i className="fa-regular fa-user" aria-hidden="true"></i>
                    </Dropdown.Toggle>
                    <Dropdown.Menu>
                      <Dropdown.ItemText className="small text-muted">{email}</Dropdown.ItemText>
                      <Dropdown.Divider />
                      <Dropdown.Item as={Link} to="/orders" onClick={close}>Orders</Dropdown.Item>
                      {canManageProducts && (
                        <Dropdown.Item as={Link} to="/admin/products" onClick={close}>Manage products</Dropdown.Item>
                      )}
                      {isAdmin && (
                        <>
                          <Dropdown.Item as={Link} to="/admin/orders" onClick={close}>Manage orders</Dropdown.Item>
                          <Dropdown.Item as={Link} to="/admin/users" onClick={close}>Manage users</Dropdown.Item>
                        </>
                      )}
                      <Dropdown.Item as="button" onClick={handleLogout}>Logout</Dropdown.Item>
                    </Dropdown.Menu>
                  </Dropdown>
                </>
              ) : (
                <>
                  <Link to="/login" className="btn btn-secondary" onClick={close}>Login</Link>
                  <Link to="/register" className="btn btn-primary" onClick={close}>Register</Link>
                </>
              )}
            </div>
          </Navbar.Collapse>
        </Container>
      </Navbar>
    </header>
  );
};
