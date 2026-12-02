import { useEffect } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { ROUTES } from '../constants/routes';
import { LOGIN_TEXTS } from '../constants/texts';
import { postTokenToOpener } from '../services/auth_service';
import { closeThisTab, replaceAddress } from '../services/page_location';
import { saveToken } from '../services/session_store';

const TOKEN_PREFIX = '#token=';

/**
 * The page the API sends the login pop-up to, with the token in the address fragment. It gives the token to the window
 * that opened the pop-up and closes; without such a window it logs in here.
 */
const LoginCompletePage = () => {
  const location = useLocation();
  const navigate = useNavigate();

  useEffect(() => {
    const token = location.hash.startsWith(TOKEN_PREFIX) ? location.hash.slice(TOKEN_PREFIX.length) : '';
    // The token must not stay in the history.
    replaceAddress(ROUTES.loginComplete);

    if (token === '') {
      void navigate(ROUTES.login, { replace: true });
      return;
    }

    if (postTokenToOpener(token)) {
      closeThisTab();
      return;
    }

    saveToken(token);
    void navigate(ROUTES.active, { replace: true });
  }, []);

  return <p role="status">{LOGIN_TEXTS.completing}</p>;
};

export default LoginCompletePage;
