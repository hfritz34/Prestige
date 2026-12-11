import { useState } from 'react';
import { isAxiosError } from 'axios';
import { Button } from '@/components/ui/button';
import useHttp from '@/hooks/useHttp';

export default function ExportMusic() {
  const { getDownload } = useHttp();
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [ready, setReady] = useState(false);
  const download = async () => {
    if (pending) return;
    setPending(true); setError(null); setReady(false);
    try {
      const blob = await getDownload('api/catalog/export');
      if (!blob.type.startsWith('application/json')) throw new Error('Unexpected export format');
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      try {
        link.href = url; link.download = 'prestige-music.json';
        document.body.appendChild(link);
        link.click();
        setReady(true);
      } finally {
        link.remove();
        // Give the browser time to begin reading the blob before releasing it.
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      }
    } catch (failure) {
      setError(isAxiosError(failure) && failure.response?.status === 413
        ? 'Your catalog is too large for this download. No partial export was created.'
        : 'Couldn’t download your music. Please try again.');
    } finally { setPending(false); }
  };
  return <section aria-labelledby="export-music-heading" className="space-y-2">
    <h2 id="export-music-heading" className="text-xl font-bold">Download your music</h2>
    <p>Your last saved profile, collection, favorites, pins, and ratings as a JSON file. Includes private saved music.</p>
    <Button onClick={() => void download()} disabled={pending}>{pending ? 'Preparing download...' : 'Download music'}</Button>
    {error && <p role="alert">{error}</p>}
    {ready && <p role="status">Your export is ready. Check your browser’s downloads.</p>}
  </section>;
}
