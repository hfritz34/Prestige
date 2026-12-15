import { useQuery } from '@tanstack/react-query';
import useHttp from './useHttp';

type Placement = { category: string; rank: number | null };
type AlbumScore = { category: string; score: number };
export type AlbumRankings = {
  id: string; name: string; artists: string[]; imageUrl: string | null;
  friend: { id: string; displayName: string } | null;
  myScore: AlbumScore | null; friendScore: AlbumScore | null;
  tracks: {
    id: string; name: string; artists: string[]; discNumber: number | null; trackNumber: number | null;
    mine: Placement | null; theirs: Placement | null;
  }[];
};

export function albumPath(id: string, compareWith?: string) {
  return `/albums/${encodeURIComponent(id)}${compareWith ? '?' + new URLSearchParams({ compareWith }) : ''}`;
}

export default function useAlbumRankings(id: string, compareWith?: string) {
  const http = useHttp();
  const params = compareWith ? '?' + new URLSearchParams({ compareWith }) : '';
  return useQuery({
    queryKey: ['albumRankings', id, compareWith],
    queryFn: () => http.getOne<AlbumRankings>(`api/catalog/albums/${encodeURIComponent(id)}/rankings${params}`),
    enabled: !!id, retry: false, gcTime: compareWith ? 0 : 60_000,
  });
}
