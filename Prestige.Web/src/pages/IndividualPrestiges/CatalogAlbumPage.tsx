import { useState } from 'react';
import { isAxiosError } from 'axios';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { useAccount } from '@/auth/AccountProvider';
import NavBar from '@/components/navigation/NavBar';
import { Button } from '@/components/ui/button';
import useAlbumRankings, { albumPath, type AlbumRankings } from '@/hooks/useAlbumRankings';
import type { MusicItem } from '@/hooks/useCatalogRatings';
import useCatalogFriends from '@/hooks/useCatalogFriends';
import useCollectionPin from '@/hooks/useCollectionPin';
import useRating from '@/hooks/useRating';
import CatalogRatingModal from '@/pages/rating/components/CatalogRatingModal';

export default function CatalogAlbumPage() {
  const { albumId = '' } = useParams();
  const [params] = useSearchParams();
  const viewer = useAccount();
  const target = params.get('compareWith');
  const friendId = target && target !== viewer.id ? target : undefined;
  const query = useAlbumRankings(albumId, friendId);
  const missing = isAxiosError(query.error) && query.error.response?.status === 404;
  return <div className="min-h-screen bg-gray-900 text-white">
    <main className="max-w-3xl mx-auto p-4 pb-24 space-y-5">
      <Link className="underline" to="/home">Your collection</Link>
      {missing ? <div role="alert" className="space-y-3">
        <p>{friendId ? 'This comparison is unavailable. Only accepted friends can share rankings.' : 'This album is unavailable.'}</p>
        {friendId && <Link className="underline" to={albumPath(albumId)}>Open just the album</Link>}
      </div> : query.isError ? <p role="alert">Couldn’t load rankings. <Button onClick={() => void query.refetch()}>Try again</Button></p>
        : query.isPending ? <p role="status">Loading album...</p>
        : <Rankings key={albumId + '/' + friendId} album={query.data} />}
    </main><NavBar />
  </div>;
}

function ComparePicker({ albumId }: { albumId: string }) {
  const friends = useCatalogFriends();
  const [open, setOpen] = useState(false);
  const query = useInfiniteQuery({
    queryKey: ['catalogFriends', 'album-picker'], enabled: open, initialPageParam: 0, retry: false,
    queryFn: ({ pageParam }) => friends.page(pageParam, 20),
    getNextPageParam: (page, _, skip) => page.length === 20 ? skip + 20 : undefined,
  });
  const people = [...new Map(query.data?.pages.flat().map(person => [person.id, person])).values()];
  return <div className="space-y-2">
    <Button variant="secondary" aria-expanded={open} onClick={() => setOpen(!open)}>{open ? 'Close friends' : 'Compare with a friend'}</Button>
    {open && <div className="space-y-2">
      {query.isPending && <p role="status">Loading friends...</p>}
      {query.isError && <p role="alert">Couldn’t load friends. <button className="underline"
        onClick={() => void (query.isFetchNextPageError ? query.fetchNextPage() : query.refetch())}>Try again</button></p>}
      {query.isSuccess && !people.length && <Link className="underline" to="/friends">Find friends to compare with</Link>}
      <ul className="flex flex-wrap gap-3">{people.map(person => <li key={person.id}>
        <Link className="underline break-words" to={albumPath(albumId, person.id)}>{person.nickname || person.name}</Link>
      </li>)}</ul>
      {query.hasNextPage && !query.isFetchNextPageError && <Button disabled={query.isFetching} onClick={() => void query.fetchNextPage()}>More friends</Button>}
    </div>}
  </div>;
}

function ShareRankings({ albumId }: { albumId: string }) {
  const viewer = useAccount();
  const [status, setStatus] = useState<'copied' | 'manual'>();
  const url = new URL(albumPath(albumId, viewer.id), window.location.origin).href;
  const copy = async () => {
    try { await navigator.clipboard.writeText(url); setStatus('copied'); }
    catch { setStatus('manual'); }
  };
  return <div className="space-y-2">
    <Button variant="secondary" onClick={() => void copy()}>Copy my ranking link</Button>
    {status === 'copied' && <p role="status">Link copied. Only accepted friends can see your ratings.</p>}
    {status === 'manual' && <label className="block">Copy your link for friends
      <input className="w-full p-2 rounded bg-gray-800" readOnly value={url} onFocus={event => event.target.select()} />
    </label>}
  </div>;
}

function Rankings({ album }: { album: AlbumRankings }) {
  const [sort, setSort] = useState<'release' | 'mine' | 'theirs'>(album.friend ? 'theirs' : 'release');
  const [selected, setSelected] = useState<MusicItem>();
  const navigate = useNavigate();
  const rating = useRating();
  const categories = useQuery({ queryKey: ['ratingCategories'], queryFn: rating.getRatingCategories, enabled: !!selected, retry: false });
  const pin = useCollectionPin('album', album.id);
  const friend = album.friend;
  const rows = [...album.tracks];
  if (sort !== 'release') rows.sort((a, b) => (a[sort]?.rank ?? Infinity) - (b[sort]?.rank ?? Infinity));
  const title = album.artists.join(', ');
  const imageUrl = album.imageUrl ?? undefined;
  const summary = (side: 'mine' | 'theirs') => {
    const count = rows.filter(row => row[side]).length;
    const score = side === 'mine' ? album.myScore : album.friendScore;
    return <div className="min-w-0 space-y-1 rounded-lg bg-gray-800 p-3">
      <h2 className="font-bold break-words">{side === 'mine' ? 'You' :
        <Link className="underline" to={`/friends/${encodeURIComponent(friend!.id)}`}>{friend!.displayName}</Link>}</h2>
      <p>{score ? `${score.category} · ${score.score.toFixed(1)}/10` : 'Album unrated'}</p>
      <p className="text-sm text-gray-300">{count} of {rows.length} tracks rated</p>
    </div>;
  };
  return <>
    <header className="flex items-center gap-4">
      {imageUrl && <img src={imageUrl} alt="" className="w-24 h-24 object-cover rounded" />}
      <div className="min-w-0 break-words"><h1 className="text-2xl font-bold">{album.name}</h1><p>{title}</p></div>
    </header>
    <div className={friend ? 'grid grid-cols-2 gap-3' : ''}>{summary('mine')}{friend && summary('theirs')}</div>
    <div className="flex flex-wrap gap-2">
      <Button variant="secondary" onClick={() => setSelected({ type: 'album', id: album.id, name: album.name, subtitle: title, imageUrl })}>
        {album.myScore ? 'Re-rate album' : 'Rate album'}
      </Button>
      <Button variant="secondary" disabled={pin.pending} aria-pressed={pin.isPinned} onClick={pin.toggle}>{pin.isPinned ? 'Unpin album' : 'Pin album'}</Button>
      {friend ? <Button variant="secondary" onClick={() => navigate(albumPath(album.id))}>End comparison</Button> : <ComparePicker albumId={album.id} />}
      {(album.myScore || rows.some(row => row.mine)) && <ShareRankings albumId={album.id} />}
    </div>
    {pin.error && <p role="alert">Couldn’t update pin status. <button className="underline" onClick={pin.retry}>Try again</button></p>}
    <section className="space-y-3" aria-label="Track rankings">
      <h2 className="text-xl font-bold">Track rankings</h2>
      {!rows.length ? <p>No tracks are available for this release yet.</p> : <>
        <p className="text-sm text-gray-300">Ranks include rated tracks only. Unrated tracks appear last when sorting by rank.</p>
        <label className="flex items-center gap-3">Order by
          <select className="min-w-0 max-w-[68%] bg-gray-800 rounded p-2" value={sort} onChange={event => setSort(event.target.value as typeof sort)}>
            <option value="release">Track list</option><option value="mine">My ranking</option>
            {friend && <option value="theirs">{friend.displayName}’s ranking</option>}
          </select>
        </label>
        <ol className="divide-y divide-gray-700">
          {rows.map(track => <li key={track.id} className="flex items-center gap-3 py-3">
            <div className="min-w-0 flex-1 break-words">
              <h3 className="font-semibold">{track.trackNumber && <span className="text-gray-400 mr-2">{(track.discNumber ?? 0) > 1 ? track.discNumber + '.' : ''}{track.trackNumber}</span>}{track.name}</h3>
              {track.artists.join(', ') !== title && <p className="text-sm text-gray-400">{track.artists.join(', ')}</p>}
              <div className="flex flex-wrap gap-x-4 text-sm">
                {(['mine', 'theirs'] as const).map(side => {
                  if (side === 'theirs' && !friend) return null;
                  const placement = track[side];
                  return <span key={side} className={side === 'mine' ? 'text-emerald-300' : 'text-sky-300'}>
                    {side === 'mine' ? 'You' : friend?.displayName} · {placement ? `${placement.rank ? '#' + placement.rank + ' ' : ''}${placement.category}` : 'Unrated'}
                  </span>;
                })}
              </div>
            </div>
            <Button variant="secondary" size="sm" aria-label={`${track.mine ? 'Re-rate' : 'Rate'} ${track.name}`}
              onClick={() => setSelected({ type: 'track', id: track.id, albumId: album.id, name: track.name,
                subtitle: track.artists.join(', ') + ' · ' + album.name, imageUrl })}>{track.mine ? 'Re-rate' : 'Rate'}</Button>
          </li>)}
        </ol>
      </>}
    </section>
    {selected && (categories.isError ? <p role="alert">Couldn’t load rating options. <button className="underline" onClick={() => void categories.refetch()}>Try again</button></p>
      : categories.isPending ? <p role="status">Loading rating options...</p>
      : <CatalogRatingModal key={selected.id} item={selected} categories={[...categories.data].sort((a, b) => a.displayOrder - b.displayOrder)} onClose={() => setSelected(undefined)} />)}
  </>;
}
