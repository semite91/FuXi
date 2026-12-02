import { useEffect, useState } from 'react';
import { Navigate, useLocation, useNavigate, useSearchParams } from 'react-router';
import { ROUTES } from '../constants/routes';
import { APP_TEXTS, LOGIN_TEXTS } from '../constants/texts';
import RotatingWord from '../components/rotating_word/rotating_word';
import { useSession } from '../hooks/use_session';
import { openGoogleLogin, tokenOfLoginMessage } from '../services/auth_service';
import { saveToken } from '../services/session_store';
import logo from '../image/fuxi_logo.png';
import './login_page.less';

const MESSAGE_EVENT = 'message';
const ERROR_PARAMETER = 'error';
const DENIED_ERROR = 'denied';

interface LoginLocationState {
  /** Where the app was going before the login page opened, for example a notification click. */
  from?: string;
}

/** The login page: the logo and the Google login, which opens in another window. */
const LoginPage = () => {
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams] = useSearchParams();
  const { isLoggedIn } = useSession();
  const [isBlocked, setIsBlocked] = useState(false);
  const from = (location.state as LoginLocationState | null)?.from ?? ROUTES.active;
  const errorResult = searchParams.get(ERROR_PARAMETER);

  // The pop-up posts the token; only a message from this app's own origin counts.
  useEffect(() => {
    const onMessage = (event: MessageEvent<unknown>) => {
      const token = tokenOfLoginMessage(event);

      if (token !== null) {
        saveToken(token);
        void navigate(from, { replace: true });
      }
    };
    window.addEventListener(MESSAGE_EVENT, onMessage);

    return () => window.removeEventListener(MESSAGE_EVENT, onMessage);
  }, [from, navigate]);

  if (isLoggedIn) {
    return <Navigate to={from} replace />;
  }

  const startLogin = () => setIsBlocked(!openGoogleLogin());
  const message = isBlocked
    ? LOGIN_TEXTS.popupBlocked
    : errorResult === null
      ? ''
      : errorResult === DENIED_ERROR
        ? LOGIN_TEXTS.denied
        : LOGIN_TEXTS.failed;

  return (
    <>
      <header className="login-header">
        <img className="login-header__logo" src={logo} alt={APP_TEXTS.name} />
        {/* The heading keeps its full text for screen readers; the visible word rotates. */}
        <h1 className="login-header__title" aria-label={LOGIN_TEXTS.title}>
          <RotatingWord words={LOGIN_TEXTS.welcomeWords} />
        </h1>
        <p className="login-header__tagline">{LOGIN_TEXTS.tagline}</p>
      </header>
      <main className="app__content">
        <div className="login-page">
          <button type="button" className="login-page__button" onClick={startLogin}>
            {LOGIN_TEXTS.continueWithGoogle}
          </button>
          {message !== '' && (
            <p className="login-page__message" role="alert">
              {message}
            </p>
          )}
        </div>
      </main>
      <footer className="login-footer">
        <span>{LOGIN_TEXTS.footer}</span>
        <small className="login-footer__whisper">{LOGIN_TEXTS.whisper}</small>
      </footer>
    </>
  );
};

export default LoginPage;
