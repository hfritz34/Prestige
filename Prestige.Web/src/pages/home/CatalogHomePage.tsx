import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useInfiniteQuery } from '@tanstack/react-query';
import NavBar from '@/components/navigation/NavBar';
import CatalogMusicCard from '@/components/catalog/CatalogMusicCard';
import { Button } from '@/components/ui/button';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import useCollection, { type CollectionEntry, type ItemType } from '@/hooks/useCollection';
import { musicItem } from '@/hooks/useCatalogRatings';
import useRedirectToPrestigePages from '@/hooks/useRedirectToPrestigePages';
import { HomeSearchBar } from './components/HomeSearchBar';

const pageSize = 30;
const labels = { track: 'Tracks', album: 'Albums', artist: 'Artists' } as const;

export default function CatalogHomePage() {
  const [type, setType] = useState<ItemType>('track');
  const [filter, setFilter] = useState('saved');
  const collection = useCollection();
  const redirect = useRedirectToPrestigePages();
  const saved = useInfiniteQuery({
    queryKey: ['collection', 'lists', 'home', type, filter],
    queryFn: ({ pageParam }) => collection.page({ itemType: type,
      favoritesOnly: filter === 'favorites' ? true : undefined,
      pinnedOnly: filter === 'pinned' ? true : undefined }, pageParam, pageSize),
    initialPageParam: 0,
    getNextPageParam: (lastPage, _pages, lastPageParam) => lastPage.length === pageSize ? lastPageParam + pageSize : undefined,
    retry: false,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  });
  // Offset pages can overlap if the collection changes between requests; show each entry once.
  const entries = [...new Map((saved.data?.pages.flat() ?? []).map(entry => [`${entry.itemType}-${entry.itemId}`, entry])).values()];
  const open = (entry: CollectionEntry) => {
    const common = { totalTime: 0, hasListeningHistory: false, isPinned: entry.isPinned };
    if (entry.track) {
      const track = entry.track;
      redirect.redirectToSongPage({ ...common, trackId: track.id, trackName: track.name,
        albumId: track.album.id, albumName: track.album.name,
        artistName: track.artists.map(artist => artist.name).join(', '), imageUrl: track.album.images[0]?.url || '' });
    } else if (entry.album) {
      const album = entry.album;
      redirect.redirectToAlbumPage({ ...common, albumId: album.id, albumName: album.name,
        artistName: album.artists.map(artist => artist.name).join(', '), imageUrl: album.images[0]?.url || '' });
    } else if (entry.artist) {
      const artist = entry.artist;
      redirect.redirectToArtistPage({ ...common, artistId: artist.id, artistName: artist.name, imageUrl: artist.images[0]?.url || '' });
    }
  };
  return <div className="min-h-screen bg-gray-900 text-white">
    <main className="max-w-4xl mx-auto p-4 pb-24 space-y-4">
      <header className="space-y-2">
        <h1 className="text-2xl font-bold">Your music collection</h1>
        <p>Find music you love, rank your favorites, and build your showcase.</p>
        <div className="flex flex-wrap gap-4">
          <Link className="underline" to="/rating">Rate music</Link>
          <Link className="underline" to="/profile">Your showcase</Link>
          <Link className="underline" to="/friends">Find friends</Link>
        </div>
      </header>
      <Tabs value={type} onValueChange={value => setType(value as ItemType)}><TabsList aria-label="Music type">
        {Object.entries(labels).map(([value, label]) => <TabsTrigger key={value} value={value}>{label}</TabsTrigger>)}
      </TabsList></Tabs>
      <HomeSearchBar contentType={labels[type]} />
      <Tabs value={filter} onValueChange={setFilter}><TabsList aria-label="Collection filter">
        <TabsTrigger value="saved">Saved music</TabsTrigger>
        <TabsTrigger value="favorites">Favorites</TabsTrigger>
        <TabsTrigger value="pinned">Pinned</TabsTrigger>
      </TabsList></Tabs>
      <p>Friends can see your favorites, pins, and ratings. Other saved music stays private.</p>
      {saved.isError && <p role="alert">Couldn’t load {saved.isFetchNextPageError ? 'more' : 'your'} music.{' '}
        <Button disabled={saved.isFetching} onClick={() => void (saved.isFetchNextPageError ? saved.fetchNextPage() : saved.refetch())}>Try again</Button>
      </p>}
      {saved.isPending ? <p role="status">Loading your collection...</p>
        : <section aria-label="Your collection" className="space-y-3">
          {!saved.isError && entries.length === 0 && <p>{filter === 'saved'
            ? `No saved ${labels[type].toLowerCase()} yet. Search above to explore music, or choose Rate music to start ranking.`
            : `No ${filter === 'favorites' ? 'favorite' : 'pinned'} ${labels[type].toLowerCase()} yet. Open saved music to add it to your showcase.`}</p>}
          {entries.map(entry => {
            const item = musicItem(entry);
            return <CatalogMusicCard key={`${entry.itemType}-${entry.itemId}`} item={item}
              label={[entry.isFavorite && 'Favorite', entry.isPinned && 'Pinned', entry.rating && 'Rated'].filter(Boolean).join(' • ')}>
              {item && <Button variant="outline" className="text-gray-900" onClick={() => open(entry)} aria-label={`Open ${item.name}`}>Open</Button>}
            </CatalogMusicCard>;
          })}
        </section>}
      {saved.hasNextPage && !saved.isFetchNextPageError && <Button disabled={saved.isFetching} onClick={() => void saved.fetchNextPage()}>
        {saved.isFetchingNextPage ? 'Loading more...' : 'Load more'}
      </Button>}
    </main><NavBar />
  </div>;
}
