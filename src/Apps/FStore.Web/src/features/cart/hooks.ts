import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getBasket, addToBasket, setBasketItem, clearBasket } from '../../api/basket';
import { useAuth } from '../auth/AuthContext';

export const useBasket = () => {
  const { userId } = useAuth();

  return useQuery({
    queryKey: ['basket', userId],
    queryFn: () => getBasket(),
    enabled: !!userId,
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