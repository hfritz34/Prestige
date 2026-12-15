import { useAccount } from '@/auth/AccountProvider';
import { Navigate, useLocation } from 'react-router-dom';

const AuthPage: React.FC = () => {
  const account = useAccount();
  const { state } = useLocation();
  return <Navigate to={account.isSetup ? state?.albumPath ?? '/home' : '/profile-setup'} state={state} replace />;
};

export default AuthPage;
