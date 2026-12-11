import { NavLink } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';

const chip = ({ isActive }: { isActive: boolean }) => `chip text-decoration-none ${isActive ? 'active' : ''}`;

/** Switches between the admin areas. A Vendor only has Products. */
export const AdminNav = () => {
  const { isAdmin } = useAuth();
  return (
    <nav className="chip-row mb-4" aria-label="Admin sections">
      <NavLink to="/admin/products" className={chip}>Products</NavLink>
      {isAdmin && <NavLink to="/admin/orders" className={chip}>Orders</NavLink>}
      {isAdmin && <NavLink to="/admin/users" className={chip}>Users</NavLink>}
    </nav>
  );
};
