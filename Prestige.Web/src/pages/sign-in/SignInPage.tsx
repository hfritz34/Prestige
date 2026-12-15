import { Button } from '@/components/ui/button';
import { useAuth0 } from '@auth0/auth0-react';
import React from 'react';
import { useParams, useSearchParams } from 'react-router-dom';
import { albumPath } from '@/hooks/useAlbumRankings';
import { usesCatalogCollections } from '@/config/catalog';

const SignInPage: React.FC = () => {
    const { loginWithRedirect } = useAuth0();

    const { albumId } = useParams();
    const [params] = useSearchParams();
    const returnTo = usesCatalogCollections && albumId ? albumPath(albumId, params.get('compareWith') ?? undefined) : undefined;

    return (
        <div className="h-screen w-screen flex flex-col justify-center items-center gap-[10%]">
            <h1 className="text-center ">Welcome to Prestige</h1>
            {returnTo && <p>Sign in to open this album. Shared rankings are visible to accepted friends.</p>}
            <Button className="w-2/3 active:bg-spotify-green active:text-spotify-black" variant="outline" onClick={() => loginWithRedirect({ appState: { returnTo } })}>Sign in</Button>
        </div>
    );
};

export default SignInPage;