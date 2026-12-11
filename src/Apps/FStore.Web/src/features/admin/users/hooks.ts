import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getUser, getUsers, lockUser, setUserRoles, unlockUser } from '../../../api/users';
import type { UserFilters } from '../../../api/users';
import { useAuth } from '../../auth/AuthContext';

/** Keys are namespaced per signed-in user, like every other query key. */
export const useUsers = (filters: UserFilters, options: { enabled?: boolean } = {}) => {
  const { userId, isAdmin } = useAuth();
  return useQuery({
    queryKey: ['admin-users', userId, filters.search ?? '', filters.role ?? 'all', filters.page ?? 1, filters.pageSize ?? 0],
    queryFn: () => getUsers(filters),
    enabled: !!userId && isAdmin && (options.enabled ?? true),
    placeholderData: keepPreviousData,
  });
};

export const useUser = (id: string | undefined) => {
  const { userId, isAdmin } = useAuth();
  return useQuery({
    queryKey: ['admin-user', userId, id],
    queryFn: () => getUser(id!),
    enabled: !!id && !!userId && isAdmin,
  });
};

const useUserMutation = <T,>(call: (arg: T) => Promise<unknown>, idOf: (arg: T) => string) => {
  const queryClient = useQueryClient();
  const { userId } = useAuth();

  return useMutation({
    mutationFn: call,
    // Runs on success and on a 409 alike: either way the page must show what the server has now.
    onSettled: (_data, _error, arg) =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['admin-users', userId] }),
        queryClient.invalidateQueries({ queryKey: ['admin-user', userId, idOf(arg)] }),
      ]),
  });
};

export const useSetUserRoles = () =>
  useUserMutation((arg: { id: string; roles: string[] }) => setUserRoles(arg.id, arg.roles), (arg) => arg.id);

export const useLockUser = () => useUserMutation((id: string) => lockUser(id), (id) => id);

export const useUnlockUser = () => useUserMutation((id: string) => unlockUser(id), (id) => id);
