import { Navigate, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router';
import AppHeader from './components/app_header/app_header';
import ToastRegion from './components/toast/toast';
import { ROUTES } from './constants/routes';
import { APP_TEXTS, MENU_TEXTS, USER_TEXTS } from './constants/texts';
import { useCurrentUser } from './hooks/use_current_user';
import { useSession } from './hooks/use_session';
import logo from './image/fuxi_logo.png';
import ConfigPage from './pages/config_page';
import FlashcardPage from './pages/flashcard_page';
import LoginCompletePage from './pages/login_complete_page';
import LoginPage from './pages/login_page';
import SchedulePage from './pages/schedule_page';
import SettingsPage from './pages/settings_page';
import WordsPage from './pages/words_page';
import { clearToken } from './services/session_store';

const MENU_ITEMS = [
  { label: MENU_TEXTS.active, path: ROUTES.active },
  { label: MENU_TEXTS.words, path: ROUTES.words },
  { label: MENU_TEXTS.schedule, path: ROUTES.schedule },
  { label: MENU_TEXTS.config, path: ROUTES.config },
  { label: MENU_TEXTS.settings, path: ROUTES.settings },
] as const;

const ACTIVE_KEY = 'active';
const FLASHCARD_KEY = 'flashcard';

/** The header and the page of a logged-in user. Without a session the login page opens, and returns here after it. */
const SessionLayout = () => {
  const navigate = useNavigate();
  const location = useLocation();
  const { isLoggedIn } = useSession();
  const user = useCurrentUser();

  if (!isLoggedIn) {
    return <Navigate to={ROUTES.login} replace state={{ from: location.pathname + location.search }} />;
  }

  return (
    <>
      <AppHeader
        logoSource={logo}
        logoText={APP_TEXTS.name}
        menuLabel={APP_TEXTS.openMenu}
        items={MENU_ITEMS}
        homePath={ROUTES.words}
        onNavigate={(path) => void navigate(path)}
        user={user}
        logoutLabel={USER_TEXTS.logout}
        onLogout={clearToken}
      />
      <main className="app__content">
        <Outlet />
      </main>
    </>
  );
};

/** The routes: the login pages, and every other page behind the login. The router itself is added by main.tsx, or by a test. */
const App = () => (
  <div className="app">
    <Routes>
      <Route path={ROUTES.login} element={<LoginPage />} />
      <Route path={ROUTES.loginComplete} element={<LoginCompletePage />} />
      <Route element={<SessionLayout />}>
        <Route path={ROUTES.words} element={<WordsPage />} />
        <Route path={ROUTES.flashcard} element={<FlashcardPage key={FLASHCARD_KEY} usesWordIds />} />
        <Route path={ROUTES.active} element={<FlashcardPage key={ACTIVE_KEY} usesWordIds={false} />} />
        <Route path={ROUTES.schedule} element={<SchedulePage />} />
        <Route path={ROUTES.config} element={<ConfigPage />} />
        <Route path={ROUTES.settings} element={<SettingsPage />} />
        <Route path={ROUTES.unknown} element={<Navigate to={ROUTES.active} replace />} />
      </Route>
    </Routes>
    <ToastRegion closeLabel={APP_TEXTS.closeDialog} />
  </div>
);

export default App;
