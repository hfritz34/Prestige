import { useState } from 'react';
import { Link, Navigate, useLocation } from 'react-router-dom';
import { useInfiniteQuery } from '@tanstack/react-query';
import NavBar from '@/components/navigation/NavBar';
import { Button } from '@/components/ui/button';
import useAlbumRankings, { albumPath } from '@/hooks/useAlbumRankings';
import type { MusicItem } from '@/hooks/useCatalogRatings';
import useHttp from '@/hooks/useHttp';
import useCollectionPin from '@/hooks/useCollectionPin';
import CatalogRatingDialog from '@/pages/rating/components/CatalogRatingDialog';

type ArtistRelease = {
  id: string; name: string; imageUrl: string | null; trackCount: number; ratedTracks: number;
  myScore: { category: string; score: number } | null;
};

function ArtistAlbums({ id }: { id: string }) {
  const http = useHttp();
  const releases = useInfiniteQuery({
    queryKey: ['artistAlbums', 'catalog', id], initialPageParam: 0, retry: false,
    queryFn: ({ pageParam }) => http.getMany<ArtistRelease>(
      `api/catalog/artists/${encodeURIComponent(id)}/albums?skip=${pageParam}&take=20`),
    getNextPageParam: (page, _, skip) => page.length === 20 ? skip + 20 : undefined,
  });
  const rows = [...new Map(releases.data?.pages.flat().map(album => [album.id, album])).values()];
  return <section className="space-y-3" aria-label="Artist releases">
    <h2 className="text-xl font-bold">Albums in the catalog</h2>
    {releases.isPending && <p role="status">Loading albums...</p>}
    {releases.isError && <p role="alert">Couldn’t load albums. <button className="underline"
      onClick={() => void (releases.isFetchNextPageError ? releases.fetchNextPage() : releases.refetch())}>Try again</button></p>}
    {releases.isSuccess && !rows.length && <p>No albums in the catalog yet.</p>}
    {rows.map(album => <Link key={album.id} className="flex items-center gap-3 rounded-lg bg-gray-800 p-3" to={albumPath(album.id)}>
      {album.imageUrl && <img src={album.imageUrl} alt="" className="w-14 h-14 object-cover rounded" />}
      <div className="min-w-0 break-words">
        <h3 className="font-bold underline">{album.name}</h3>
        <p>{album.myScore ? `${album.myScore.category} · ${album.myScore.score.toFixed(1)}/10` : 'Album unrated'}</p>
        <p className="text-sm text-gray-300">{album.ratedTracks} of {album.trackCount} tracks rated</p>
      </div>
    </Link>)}
    {releases.hasNextPage && !releases.isFetchNextPageError &&
      <Button variant="secondary" disabled={releases.isFetching} onClick={() => void releases.fetchNextPage()}>More albums</Button>}
  </section>;
}

function TrackRank({ albumId, id }: { albumId: string; id: string }) {
  const query = useAlbumRankings(albumId);
  const track = query.data?.tracks.find(row => row.id === id);
  const count = query.data?.tracks.filter(row => row.mine).length;
  return <section className="space-y-3">
    <h2 className="text-xl font-bold">Your album ranking</h2>
    {query.isError ? <p role="alert">Couldn’t load your rank. <button className="underline" onClick={() => void query.refetch()}>Try again</button></p>
      : query.isPending ? <p role="status">Loading your rank...</p>
      : !track ? <p>This track is unavailable on this release.</p>
      : track.mine ? <p>{track.mine.category}{track.mine.rank && ` · #${track.mine.rank} of ${count} rated tracks`}</p>
      : <p>You haven’t ranked this track yet.</p>}
    <Link className="inline-block underline" to={albumPath(albumId)}>Open album and compare rankings</Link>
  </section>;
}

export default function CatalogMusicDetail({ type }: { type: 'track' | 'artist' }) {
  const { state } = useLocation();
  if (!(type === 'track' ? state?.trackId && state.albumId : state?.artistId)) return <Navigate to="/home" replace />;
  const item: MusicItem = type === 'track'
    ? { type, id: state.trackId, name: state.trackName, albumId: state.albumId,
        subtitle: [state.artistName, state.albumName].filter(Boolean).join(' · '), imageUrl: state.imageUrl }
    : { type, id: state.artistId, name: state.artistName, subtitle: 'Artist', imageUrl: state.imageUrl };
  return <Detail key={item.id} item={item} />;
}

function Detail({ item }: { item: MusicItem }) {
  const pin = useCollectionPin(item.type, item.id);
  const [rating, setRating] = useState(false);
  return <div className="min-h-screen bg-gray-900 text-white">
    <main className="max-w-3xl mx-auto p-4 pb-24 space-y-5">
      <Link className="underline" to="/home">Your collection</Link>
      <header className="flex items-center gap-4">
        {item.imageUrl && <img src={item.imageUrl} alt="" className="w-24 h-24 object-cover rounded" />}
        <div className="min-w-0 break-words"><h1 className="text-2xl font-bold">{item.name}</h1><p>{item.subtitle}</p></div>
      </header>
      <div className="flex flex-wrap gap-3">
        <Button variant="secondary" onClick={() => setRating(true)}>Rate {item.type}</Button>
        <Button variant="secondary" disabled={pin.pending} aria-pressed={pin.isPinned} onClick={pin.toggle}>{pin.isPinned ? 'Unpin' : 'Pin'}</Button>
      </div>
      {pin.error && <p role="alert">Couldn’t update pin status. <button className="underline" onClick={pin.retry}>Try again</button></p>}
      {rating && <CatalogRatingDialog item={item} onClose={() => setRating(false)} />}
      {item.type === 'artist' ? <ArtistAlbums id={item.id} /> : <TrackRank albumId={item.albumId!} id={item.id} />}
    </main><NavBar />
  </div>;
}
