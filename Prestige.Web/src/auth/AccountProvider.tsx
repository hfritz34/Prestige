import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { isAxiosError } from 'axios';
import DeletedAccountNotice from './DeletedAccountNotice';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import useHttp from '@/hooks/useHttp';
import type { UserResponse } from '@/hooks/useUsers';

const AccountContext = createContext<UserResponse | null>(null);
const AccountDeletionContext = createContext<(() => Promise<void>) | null>(null);
export const accountQueryKey = ['account'] as const;

export function AccountProvider({ children }: { children: ReactNode }) {
  const { getOne } = useHttp();
  const queryClient = useQueryClient();
  const [deleted, setDeleted] = useState(false);
  const forgetAccount = useCallback(async () => {
    setDeleted(true);
    await queryClient.cancelQueries();
    queryClient.clear();
  }, [queryClient]);
  const account = useQuery({
    queryKey: accountQueryKey,
    queryFn: () => getOne<UserResponse>('users/me'),
    enabled: !deleted,
    staleTime: Infinity,
    retry: false,
  });

  const revoked = isAxiosError(account.error) && account.error.response?.status === 410
    && account.error.response.data?.code === 'account_deleted';
  useEffect(() => { if (revoked) void forgetAccount(); }, [revoked, forgetAccount]);

  if (deleted || revoked) return <DeletedAccountNotice />;
  if (account.isError) {
    return (
      <main role="alert">
        <p>We couldn’t load your Prestige account.</p>
        <button type="button" onClick={() => void account.refetch()}>Try again</button>
      </main>
    );
  }
  if (!account.data) return <div role="status">Loading your account...</div>;

  return <AccountDeletionContext.Provider value={forgetAccount}>
    <AccountContext.Provider value={account.data}>{children}</AccountContext.Provider>
  </AccountDeletionContext.Provider>;
}

export function useAccount() {
  const account = useContext(AccountContext);
  if (!account) throw new Error('useAccount must be used inside AccountProvider');
  return account;
}

export function useAccountDeletion() {
  const forgetAccount = useContext(AccountDeletionContext);
  if (!forgetAccount) throw new Error('useAccountDeletion must be used inside AccountProvider');
  return forgetAccount;
}
