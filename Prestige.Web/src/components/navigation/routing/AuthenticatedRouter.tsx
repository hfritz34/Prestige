import { Navigate, createBrowserRouter } from 'react-router-dom';
import FriendsPage from "@/pages/friends/FriendsPage";
import HomePage from "@/pages/home/HomePage";
import ProfilePage from "@/pages/profile/ProfilePage";
import ProfileSetupPage from "@/pages/profile-setup/ProfileSetupPage";
import SplashPage from '@/pages/SplashPage';
import SettingsPage from '@/pages/Settings/SettingsPage';
import SongPage from '@/pages/IndividualPrestiges/SongPage';
import AuthPage from '@/pages/auth/AuthPage';
import AddFavoritesPage from '@/pages/profile-setup/AddFavoritesPage';
import CatalogMusicDetail from '@/pages/IndividualPrestiges/CatalogMusicDetail';
import CatalogAlbumPage from '@/pages/IndividualPrestiges/CatalogAlbumPage';
import { usesCatalogCollections } from '@/config/catalog';
import AlbumPage from '@/pages/IndividualPrestiges/AlbumPage';
import ArtistPage from '@/pages/IndividualPrestiges/ArtistPage';
import FriendProfilePage from '@/pages/friends/FriendProfilePage';
import LandingPage from "@/pages/landing/LandingPage";
import RatingPage from '@/pages/rating/RatingPage';


const AuthenticatedRouter = createBrowserRouter([
    {
        path: "/",
        element: <SplashPage />,
    },
    {
        path: "/landing",
        element: <LandingPage />,
    },
    {
        path: "/profile-setup",
        element: <ProfileSetupPage />,
    },
    {
        path: "/add-favorites",
        element: <AddFavoritesPage />
    },
    {
        path: "/authorization",
        element: <AuthPage />,
    },
    {
        path: "/home",
        element: <HomePage />,
    },
    {
        path: "/friends",
        element: <FriendsPage />,
    },
    {
        path: "/friends/:friendId",
        element: <FriendProfilePage />, 
    },
    {
        path: "/profile",
        element: <ProfilePage />,
    },
    {
        path: "/rating",
        element: <RatingPage />,
    },
    {
        path: '/settings',
        element: <SettingsPage />
    },
    {
        path: "/albums/:albumId",
        element: usesCatalogCollections ? <CatalogAlbumPage /> : <Navigate to="/home" replace />,
    },
    {
        path: "/prestige",
        children: [
            {
                path: "song",
                element: usesCatalogCollections ? <CatalogMusicDetail type="track" /> : <SongPage />,
            },
            {
                path: "album",
                element: <AlbumPage />,
            },
            {
                path: "artist",
                element: usesCatalogCollections ? <CatalogMusicDetail type="artist" /> : <ArtistPage />,
            },
        ],
    },
    {
        path: '*',
        element: <Navigate to="/home" />,
    }
]);

export default AuthenticatedRouter;