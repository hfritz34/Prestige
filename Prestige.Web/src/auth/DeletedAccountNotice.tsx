import { useState } from 'react';
import { useAuth0 } from '@auth0/auth0-react';
import { Button } from '@/components/ui/button';

export default function DeletedAccountNotice() {
  const { logout } = useAuth0();
  const [pending, setPending] = useState(false);
  const [error, setError] = useState(false);
  const signOut = async () => {
    setPending(true); setError(false);
    try { await logout({ logoutParams: { returnTo: window.location.origin } }); }
    catch { setError(true); setPending(false); }
  };
  return <main className="min-h-screen bg-gray-900 text-white p-6">
    <div className="max-w-xl mx-auto space-y-4">
      <h1 className="text-2xl font-bold">Your Prestige account has been deleted</h1>
      <p>Your account data has been removed from Prestige’s active database. This login can no longer create or access a Prestige account.</p>
      <p>A sign-in reference is retained to prevent account recreation. Your external login-provider account is separate; existing backups are not erased by this action.</p>
      <Button disabled={pending} onClick={() => void signOut()}>{pending ? 'Logging out...' : 'Log out'}</Button>
      {error && <p role="alert">Couldn’t log out. Your Prestige account is still deleted. Please try again.</p>}
    </div>
  </main>;
}
