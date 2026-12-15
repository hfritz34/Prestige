import { useQuery } from '@tanstack/react-query';
import type { MusicItem } from '@/hooks/useCatalogRatings';
import useRating from '@/hooks/useRating';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Button } from '@/components/ui/button';
import CatalogRatingModal from './CatalogRatingModal';

// Fetch categories only after a listener chooses to rate an item on a detail page.
export default function CatalogRatingDialog({ item, onClose }: { item: MusicItem; onClose: () => void }) {
  const service = useRating();
  const categories = useQuery({ queryKey: ['ratingCategories'], queryFn: service.getRatingCategories, retry: false });
  if (categories.isSuccess) return <CatalogRatingModal item={item} onClose={onClose}
    categories={[...categories.data].sort((a, b) => a.displayOrder - b.displayOrder)} />;
  return <Dialog open onOpenChange={open => { if (!open) onClose(); }}>
    <DialogContent aria-describedby={undefined}>
      <DialogHeader><DialogTitle>Rate {item.name}</DialogTitle></DialogHeader>
      {categories.isError ? <p role="alert">Couldn’t load rating options. <Button onClick={() => void categories.refetch()}>Try again</Button></p>
        : <p role="status">Loading rating options...</p>}
      <Button variant="ghost" onClick={onClose}>Cancel</Button>
    </DialogContent>
  </Dialog>;
}
