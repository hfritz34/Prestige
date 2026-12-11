import { useState } from 'react';
import useHttp from '@/hooks/useHttp';
import { useAccountDeletion } from '@/auth/AccountProvider';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { AlertDialog, AlertDialogCancel, AlertDialogContent, AlertDialogDescription,
  AlertDialogFooter, AlertDialogHeader, AlertDialogTitle, AlertDialogTrigger } from '@/components/ui/alert-dialog';

export default function DeleteAccount({ disabled }: { disabled: boolean }) {
  const { deleteAccount } = useHttp();
  const forgetAccount = useAccountDeletion();
  const [open, setOpen] = useState(false);
  const [confirmation, setConfirmation] = useState('');
  const [pending, setPending] = useState(false);
  const [error, setError] = useState(false);
  const remove = async () => {
    if (pending || confirmation !== 'DELETE') return;
    setPending(true); setError(false);
    try { await deleteAccount(); await forgetAccount(); }
    catch { setError(true); setPending(false); }
  };
  return <section aria-labelledby="delete-account-heading" className="space-y-2">
    <h2 id="delete-account-heading" className="text-xl font-bold">Delete account</h2>
    <p>Permanently remove your Prestige profile, saved music, ratings, friendships, and account history. Download your music above first if you want to keep a copy.</p>
    <AlertDialog open={open} onOpenChange={value => {
      if (pending) return;
      setOpen(value); setConfirmation(''); setError(false);
    }}>
      <AlertDialogTrigger asChild><Button variant="destructive" disabled={disabled}>Delete my account</Button></AlertDialogTrigger>
      <AlertDialogContent className="max-h-[90dvh] overflow-y-auto">
        <AlertDialogHeader>
          <AlertDialogTitle>Delete your Prestige account permanently?</AlertDialogTitle>
          <AlertDialogDescription>
            Your profile, saved music, ratings, friendships, and account history will be removed from the active database. This cannot be undone.
            A sign-in reference is retained to prevent recreation: you cannot use this login to create another Prestige account.
            Your external login-provider account and existing backups are not deleted by this action.
          </AlertDialogDescription>
        </AlertDialogHeader>
        <div className="space-y-2">
          <label htmlFor="delete-account-confirmation">Type DELETE to confirm</label>
          <Input id="delete-account-confirmation" value={confirmation} autoComplete="off" disabled={pending}
            onChange={event => setConfirmation(event.target.value)} />
          {error && <p role="alert">Couldn’t confirm deletion. Please try again. If the request already completed, retrying will show that your account is deleted.</p>}
        </div>
        <AlertDialogFooter>
          <AlertDialogCancel disabled={pending}>Cancel</AlertDialogCancel>
          <Button variant="destructive" disabled={pending || confirmation !== 'DELETE'} onClick={() => void remove()}>
            {pending ? 'Deleting account...' : 'Permanently delete account'}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  </section>;
}
