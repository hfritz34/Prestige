import { Navigate, createBrowserRouter } from 'react-router-dom';
import SignInPage from "@/pages/sign-in/SignInPage";
import SplashPage from "@/pages/SplashPage";

import LandingPage from "@/pages/landing/LandingPage.tsx";


const UnauthenticatedRouter = createBrowserRouter([
  {
    path: "/",
    element: <SplashPage />,
  },
  {
    path: "landing",
    element: <LandingPage />,
  },
  {
    path: "/albums/:albumId",
    element: <SignInPage />,
  },
  {
    path: "/sign-in",
    element: <SignInPage />,
  },
  {
    path: "/authorization",
    element: <SignInPage />,
  },
  {
    path: '*',
    element: <Navigate to= {"/sign-in"}/>
  },
]);

export default UnauthenticatedRouter;
