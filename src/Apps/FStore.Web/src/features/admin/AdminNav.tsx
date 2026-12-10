import { NavLink } from 'react-router-dom';

/** Switches between the admin areas. */
export const AdminNav = () => (
  <nav className="chip-row mb-4" aria-label="Admin sections">
    <NavLink to="/admin/products" className={({ isActive }) => `chip text-decoration-none ${isActive ? 'active' : ''}`}>
      Products
    </NavLink>
    <NavLink to="/admin/orders" className={({ isActive }) => `chip text-decoration-none ${isActive ? 'active' : ''}`}>
      Orders
    </NavLink>
  </nav>
);
