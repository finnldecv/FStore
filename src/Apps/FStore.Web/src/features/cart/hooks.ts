import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getBasket, addToBasket, setBasketItem, clearBasket } from '../../api/basket';
import { useAuth } from '../auth/AuthContext';

export const useBasket = () => {
  const { userId } = useAuth();

  return useQuery({
    queryKey: ['basket', userId],
    queryFn: () => getBasket(),
    enabled: !!userId,
    // The basket also changes on the server (stock saga, deleted products, restored carts),
    // so it is re-read whenever the cart page opens instead of trusting the 60 s default.
    staleTime: 0,
    refetchOnMount: 'always',
  });
};

export const useAddToBasket = () => {
  const queryClient = useQueryClient();
  const { userId } = useAuth();

  return useMutation({
    mutationFn: ({ productId, quantity }: { productId: string; quantity: number }) =>
      addToBasket(productId, quantity),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['basket', userId] });
    },
  });
};

export const useSetBasketItem = () => {
  const queryClient = useQueryClient();
  const { userId } = useAuth();

  return useMutation({
    mutationFn: ({ productId, quantity }: { productId: string; quantity: number }) =>
      setBasketItem(productId, quantity),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['basket', userId] });
    },
  });
};

export const useClearBasket = () => {
  const queryClient = useQueryClient();
  const { userId } = useAuth();

  return useMutation({
    mutationFn: clearBasket,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['basket', userId] });
    },
  });
};