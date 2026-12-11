import { Routes, Route } from 'react-router-dom';
import { Layout } from './shared/Layout';
import { NotFoundPage } from './shared/NotFoundPage';
import { ProtectedRoute, AdminRoute, VendorRoute } from './shared/ProtectedRoute';
import { ProductListPage } from './features/product/ProductListPage';
import { ProductDetailPage } from './features/product/ProductDetailPage';
import { CartPage } from './features/cart/CartPage';
import { CheckoutPage } from './features/order/CheckoutPage';
import { CheckoutSuccessPage } from './features/order/CheckoutSuccessPage';
import { OrderHistoryPage } from './features/order/OrderHistoryPage';
import { OrderDetailPage } from './features/order/OrderDetailPage';
import { LoginPage } from './features/auth/LoginPage';
import { RegisterPage } from './features/auth/RegisterPage';
import { AdminProductListPage } from './features/admin/AdminProductListPage';
import { ProductFormPage } from './features/admin/ProductFormPage';
import { AdminOrderListPage } from './features/admin/AdminOrderListPage';
import { AdminOrderDetailPage } from './features/admin/AdminOrderDetailPage';
import { AdminUsersPage } from './features/admin/users/AdminUsersPage';

function App() {
  return (
    <Layout>
      <Routes>
        <Route path="/" element={<ProductListPage />} />
        <Route path="/products/:id" element={<ProductDetailPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/login" element={<LoginPage />} />
        <Route element={<ProtectedRoute />}>
          <Route path="/cart" element={<CartPage />} />
          <Route path="/checkout" element={<CheckoutPage />} />
          <Route path="/checkout/success" element={<CheckoutSuccessPage />} />
          <Route path="/orders" element={<OrderHistoryPage />} />
          <Route path="/orders/:id" element={<OrderDetailPage />} />
        </Route>
        <Route element={<VendorRoute />}>
          <Route path="/admin/products" element={<AdminProductListPage />} />
          <Route path="/admin/products/create" element={<ProductFormPage />} />
          <Route path="/admin/products/edit/:id" element={<ProductFormPage />} />
        </Route>
        <Route element={<AdminRoute />}>
          <Route path="/admin/users" element={<AdminUsersPage />} />
          <Route path="/admin/orders" element={<AdminOrderListPage />} />
          <Route path="/admin/orders/:id" element={<AdminOrderDetailPage />} />
        </Route>
        <Route path="*" element={<NotFoundPage />} />
      </Routes>
    </Layout>
  );
}

export default App;