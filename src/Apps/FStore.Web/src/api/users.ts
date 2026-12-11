import { http } from './client';
import type { PagedResult } from './catalog';

export const USER_ROLES = ['Customer', 'Admin', 'Vendor'] as const;
export type UserRole = (typeof USER_ROLES)[number];

export interface UserSummary {
  id: string;
  email: string;
  displayName: string;
  roles: string[];
  isLocked: boolean;
  createdAt: string;
}

export interface User extends UserSummary {
  firstName?: string | null;
  lastName?: string | null;
}

export interface UserFilters {
  search?: string;
  role?: string;
  page?: number;
  pageSize?: number;
}

const BASE = '/identity/api/users';

/** Admin only. Newest first. */
export const getUsers = async ({ search, role, page = 1, pageSize }: UserFilters = {}): Promise<PagedResult<UserSummary>> => {
  const params = new URLSearchParams();
  if (search) params.append('search', search);
  if (role) params.append('role', role);
  params.append('page', page.toString());
  if (pageSize) params.append('pageSize', pageSize.toString());
  const { data } = await http.get<PagedResult<UserSummary>>(BASE, { params });
  return data;
};

export const getUser = async (id: string): Promise<User> => {
  const { data } = await http.get<User>(`${BASE}/${id}`);
  return data;
};

/** Replaces the whole role set. */
export const setUserRoles = async (id: string, roles: string[]): Promise<User> => {
  const { data } = await http.put<User>(`${BASE}/${id}/roles`, { roles });
  return data;
};

export const lockUser = async (id: string): Promise<User> => {
  const { data } = await http.post<User>(`${BASE}/${id}/lock`);
  return data;
};

export const unlockUser = async (id: string): Promise<User> => {
  const { data } = await http.post<User>(`${BASE}/${id}/unlock`);
  return data;
};
