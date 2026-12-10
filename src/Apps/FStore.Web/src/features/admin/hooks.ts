import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { deliverOrder, getAdminOrders, getOrderById, shipOrder } from '../../api/order';
import { useAuth } from '../auth/AuthContext';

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
