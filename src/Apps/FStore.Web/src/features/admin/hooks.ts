import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { deliverOrder, getAdminOrders, getOrderById, shipOrder } from '../../api/order';
import { assignProductOwner, getMyProducts, getProducts } from '../../api/catalog';
import { useAuth } from '../auth/AuthContext';
import { useUsers } from './users/hooks';

/** The product admin list: every product for an Admin, only the caller's own (`mine`) for a Vendor. */
export const useAdminProducts = () => {
  const { userId, isAdmin } = useAuth();
  return useQuery({
    queryKey: ['admin-products', userId, isAdmin ? 'all' : 'mine'],
    queryFn: () => (isAdmin ? getProducts(undefined, undefined, 0, 9999, 1, 100) : getMyProducts(1, 50)),
    enabled: !!userId,
  });
};

/** Whether the signed-in user may edit or delete a product: an Admin any, a Vendor only their own. The server decides for real. */
export const useCanChangeProduct = () => {
  const { userId, isAdmin, isVendor } = useAuth();
  return (product: { ownerId?: string | null }) =>
    !!isAdmin || (!!isVendor && !!userId && !!product.ownerId && product.ownerId.toLowerCase() === userId.toLowerCase());
};

/** The Vendors an Admin can pick as an owner (Catalog does not validate owner ids, so this list is the guard). */
export const useVendorOptions = () => useUsers({ role: 'Vendor', pageSize: 50 });

/** Turns an owner id into a name for an Admin: "Unowned", "You", the vendor's name, or the id when it is not in the list. */
export const useOwnerLabel = () => {
  const { userId } = useAuth();
  const { data } = useVendorOptions();
  return (ownerId?: string | null) => {
    if (!ownerId) return 'Unowned';
    if (userId && ownerId.toLowerCase() === userId.toLowerCase()) return 'You';
    const owner = data?.items.find((u) => u.id.toLowerCase() === ownerId.toLowerCase());
    return owner ? owner.displayName || owner.email : ownerId;
  };
};

/** Admin only. `ownerId` null clears the owner. */
export const useAssignProductOwner = () => {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (arg: { id: string; ownerId: string | null }) => assignProductOwner(arg.id, arg.ownerId),
    onSettled: (_data, _error, arg) =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['admin-products'] }),
        queryClient.invalidateQueries({ queryKey: ['product', arg.id] }),
        queryClient.invalidateQueries({ queryKey: ['products'] }),
      ]),
  });
};

/** Admin queries are namespaced per user, like every other query key, so a second admin never sees cached data of the first. */
export const useAdminOrders = (filters: { status?: string; page: number }) => {
  const { userId } = useAuth();
  return useQuery({
    queryKey: ['admin-orders', userId, filters.status ?? 'all', filters.page],
    queryFn: () => getAdminOrders(filters.status, filters.page),
    enabled: !!userId,
    placeholderData: keepPreviousData,
  });
};

export const useAdminOrder = (id: string | undefined) => {
  const { userId } = useAuth();
  return useQuery({
    queryKey: ['admin-order', userId, id],
    queryFn: () => getOrderById(id!),
    enabled: !!id && !!userId,
  });
};

const useFulfilment = (call: (id: string) => Promise<unknown>) => {
  const queryClient = useQueryClient();
  const { userId } = useAuth();

  // Runs on success and on a 409 alike: either way the page must show what the server has now.
  const refresh = (id: string) => Promise.all([
    queryClient.invalidateQueries({ queryKey: ['admin-orders', userId] }),
    queryClient.invalidateQueries({ queryKey: ['admin-order', userId, id] }),
    // The customer's own caches ("orders" and "order", namespaced per user).
    queryClient.invalidateQueries({ queryKey: ['orders'] }),
    queryClient.invalidateQueries({ queryKey: ['order'] }),
  ]);

  return useMutation({
    mutationFn: (id: string) => call(id),
    onSettled: (_data, _error, id) => refresh(id),
  });
};

export const useShipOrder = () => useFulfilment(shipOrder);
export const useDeliverOrder = () => useFulfilment(deliverOrder);
