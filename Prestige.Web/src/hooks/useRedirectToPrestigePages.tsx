import { usesCatalogCollections } from '@/config/catalog';
import { albumPath } from './useAlbumRankings';
import { useNavigate } from 'react-router-dom';

interface Track {
  trackId: string;
  trackName: string;
  albumName?: string;
  albumId?: string;
  artistName: string;
  totalTime: number;
  hasListeningHistory?: boolean;
  imageUrl: string;
  isPinned?: boolean;
  prestigeTier?: string;
}

interface Album {
  albumId: string;
  albumName: string;
  artistName: string;
  totalTime: number;
  hasListeningHistory?: boolean;
  imageUrl: string;
  isPinned?: boolean;
  prestigeTier?: string;
}

interface Artist {
  artistId: string;
  artistName: string;
  totalTime: number;
  hasListeningHistory?: boolean;
  imageUrl: string;
  isPinned?: boolean;
  prestigeTier?: string;
}

const useRedirectToPrestigePages = () => {
  const navigate = useNavigate();

  const redirectToSongPage = (track: Track) => {
    navigate(`/prestige/song`, { state: track });
  };

  const redirectToAlbumPage = (album: Album) => {
    if (usesCatalogCollections) navigate(albumPath(album.albumId));
    else navigate('/prestige/album', { state: album });
  };

  const redirectToArtistPage = (artist: Artist) => {
    navigate(`/prestige/artist`, { state: artist });
  };

  return { redirectToSongPage, redirectToAlbumPage, redirectToArtistPage };
};

export default useRedirectToPrestigePages;
