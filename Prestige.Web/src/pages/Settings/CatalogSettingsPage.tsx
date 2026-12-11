import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useAuth0 } from '@auth0/auth0-react';
import { useMutation } from '@tanstack/react-query';
import { useAccount } from '@/auth/AccountProvider';
import useUser from '@/hooks/useUsers';
import ExportMusic from './ExportMusic';
import DeleteAccount from './DeleteAccount';
import NavBar from '@/components/navigation/NavBar';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription,
  AlertDialogFooter, AlertDialogHeader, AlertDialogTitle, AlertDialogTrigger } from '@/components/ui/alert-dialog';

const normalizeBio = (value: string) => value.replace(/\r\n?/g, '\n').trim() || null;

export default function CatalogSettingsPage() {
  const account = useAccount();
  const { patchProfile } = useUser();
  const { logout } = useAuth0();
  const [nickname, setNickname] = useState(account.nickName);
  const [bio, setBio] = useState(account.bio ?? '');
  const [logoutError, setLogoutError] = useState(false);
  const [signingOut, setSigningOut] = useState(false);
  const change = useMutation({
    mutationFn: () => patchProfile(nickname.trim(), normalizeBio(bio)),
    onSuccess: updated => { setNickname(updated.nickName); setBio(updated.bio ?? ''); },
  });
  const valid = nickname.trim().length > 0 && nickname.trim().length <= 20 && (normalizeBio(bio)?.length ?? 0) <= 500;
  const dirty = nickname.trim() !== account.nickName || normalizeBio(bio) !== (account.bio ?? null);
  const save = (event: FormEvent) => {
    event.preventDefault();
    if (valid && dirty && !change.isPending) change.mutate();
  };
  const discard = () => {
    setNickname(account.nickName);
    setBio(account.bio ?? '');
    change.reset();
  };
  const signOut = async () => {
    setLogoutError(false);
    setSigningOut(true);
    try { await logout({ logoutParams: { returnTo: window.location.origin } }); }
    catch { setLogoutError(true); setSigningOut(false); }
  };

  return <div className="min-h-screen bg-gray-900 text-white">
    <main className="max-w-2xl mx-auto p-4 pb-24 space-y-6">
      <header className="flex justify-between gap-4">
        <h1 className="text-2xl font-bold">Settings</h1>
        <Link className="underline" to="/profile">Your showcase</Link>
      </header>
      <section aria-labelledby="profile-settings-heading" className="space-y-3">
        <h2 id="profile-settings-heading" className="text-xl font-bold">Profile</h2>
        <form onSubmit={save} className="space-y-4">
          <div className="space-y-1">
            <label htmlFor="catalog-display-name">Display name</label>
            <Input id="catalog-display-name" value={nickname} maxLength={20} required disabled={change.isPending}
              className="bg-gray-800 text-white" aria-describedby="display-name-help"
              onChange={event => { setNickname(event.target.value); change.reset(); }} />
            <p id="display-name-help" className="text-sm text-gray-300">1–20 characters. This is how you appear to other members.</p>
          </div>
          <div className="space-y-1">
            <label htmlFor="catalog-bio">Bio</label>
            <textarea id="catalog-bio" value={bio} maxLength={500} rows={4} disabled={change.isPending}
              className="block w-full rounded-md border border-gray-600 bg-gray-800 text-white p-3"
              aria-describedby="bio-help" onChange={event => { setBio(event.target.value); change.reset(); }} />
            <p id="bio-help" className="text-sm text-gray-300">Optional. {bio.length}/500 characters.</p>
          </div>
          <div className="flex flex-wrap gap-3">
            <Button type="submit" disabled={!valid || !dirty || change.isPending}>{change.isPending ? 'Saving...' : 'Save profile'}</Button>
            <Button type="button" variant="outline" className="text-gray-900" disabled={!dirty || change.isPending} onClick={discard}>Discard changes</Button>
          </div>
          {change.isError && <p role="alert">Couldn’t save your profile. Your edits are still here. Please try again.</p>}
          {change.isSuccess && <p role="status">Profile saved.</p>}
        </form>
      </section>
      <section aria-labelledby="account-settings-heading" className="space-y-2">
        <h2 id="account-settings-heading" className="text-xl font-bold">Account</h2>
        {account.email && <p className="break-words">Email: {account.email}</p>}
        <p className="break-all text-sm text-gray-300">Account ID: {account.id}</p>
      </section>
      <ExportMusic />
      <section aria-labelledby="sharing-settings-heading" className="space-y-2">
        <h2 id="sharing-settings-heading" className="text-xl font-bold">Sharing your music</h2>
        <p>Members can find your name, display name, profile photo, and bio in people search.</p>
        <p>Accepted friends can see your showcase and ratings. Other saved music stays private.</p>
        <Link className="inline-block underline" to="/friends">Manage friends</Link>
      </section>
      <section aria-labelledby="listening-settings-heading" className="space-y-2">
        <h2 id="listening-settings-heading" className="text-xl font-bold">Listening history</h2>
        <p>Listening-history imports and prestige tracking are not available in this web version. You can rate music and share your showcase without connecting Spotify.</p>
      </section>
      <DeleteAccount disabled={change.isPending || signingOut} />
      {logoutError && <p role="alert">Couldn’t log out. Please try again.</p>}
      <AlertDialog>
        <AlertDialogTrigger asChild><Button variant="destructive" disabled={signingOut}>{signingOut ? 'Logging out...' : 'Log out'}</Button></AlertDialogTrigger>
        <AlertDialogContent>
          <AlertDialogHeader><AlertDialogTitle>Log out of Prestige?</AlertDialogTitle>
            <AlertDialogDescription>{dirty ? 'Your unsaved profile edits will be lost.' : 'Your saved music and profile will be here when you return.'}</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter><AlertDialogCancel>Cancel</AlertDialogCancel><AlertDialogAction onClick={() => void signOut()}>Log out</AlertDialogAction></AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </main><NavBar />
  </div>;
}
