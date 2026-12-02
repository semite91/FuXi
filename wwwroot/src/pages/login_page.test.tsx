// Phase 11 sections G and H (test_scenarios_2026_12_02_15_30): the login page and the session.
import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { LOGIN_TEXTS } from '../constants/texts';
import { API_URL, mockApi } from '../test/api_mock';
import { CONFIGS, TWO_CARDS } from '../test/data';
import { LOCATION_TEST_ID, renderApp } from '../test/render_app';
import { clearToken, readToken, TOKEN_KEY } from '../services/session_store';
import { makeToken } from '../test/session';
import * as pageLocation from '../services/page_location';

const USER = { name: 'Learner One', email: 'learner@example.com', picture: 'https://lh3.example/a.png' };

beforeEach(() => {
  clearToken();
  mockApi({
    'GET /api/GetWordsByActive': { body: TWO_CARDS },
    'GET /api/GetConfigs': { body: CONFIGS },
    'GET /api/GetCurrentUser': { body: USER },
  });
});

const location = () => screen.getByTestId(LOCATION_TEST_ID).textContent;
const postLoginMessage = (token: string, origin = window.location.origin) =>
  act(() => {
    window.dispatchEvent(new MessageEvent('message', { data: { type: 'fuxi-login', token }, origin }));
  });

test('G1 the login page shows the logo and the Google button', () => {
  renderApp('/login');

  expect(screen.getByRole('img', { name: 'FuXi' })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: LOGIN_TEXTS.continueWithGoogle })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Open menu' })).not.toBeInTheDocument();
});

test('G2 the button opens the Google login in a pop-up and the page stays', () => {
  const popup = vi.spyOn(pageLocation, 'openPopup').mockReturnValue({} as Window);
  renderApp('/login');

  fireEvent.click(screen.getByRole('button', { name: LOGIN_TEXTS.continueWithGoogle }));

  expect(popup).toHaveBeenCalledWith(`${API_URL}/api/GoogleLoginStart`, expect.any(String), expect.any(Number), expect.any(Number));
  expect(location()).toBe('/login');
});

test('G3 a blocked pop-up shows a message', () => {
  vi.spyOn(pageLocation, 'openPopup').mockReturnValue(null);
  renderApp('/login');

  fireEvent.click(screen.getByRole('button', { name: LOGIN_TEXTS.continueWithGoogle }));

  expect(screen.getByRole('alert')).toHaveTextContent(LOGIN_TEXTS.popupBlocked);
});

test('G4 a token from the pop-up is saved and the active words page opens', async () => {
  renderApp('/login');
  const token = makeToken();

  postLoginMessage(token);

  expect(await screen.findByRole('heading', { level: 1, name: 'Ephemeral' })).toBeInTheDocument();
  expect(location()).toBe('/active');
  expect(readToken()).toBe(token);
});

test('G5 a message from another origin is ignored', () => {
  renderApp('/login');

  postLoginMessage(makeToken(), 'https://evil.example');

  expect(location()).toBe('/login');
  expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
});

test.each([
  ['denied', LOGIN_TEXTS.denied],
  ['failed', LOGIN_TEXTS.failed],
])('G6 /login?error=%s shows its message and the button stays usable', (error, text) => {
  renderApp(`/login?error=${error}`);

  expect(screen.getByRole('alert')).toHaveTextContent(text);
  expect(screen.getByRole('button', { name: LOGIN_TEXTS.continueWithGoogle })).toBeEnabled();
});

test.each(['/words', '/active', '/schedule', '/config', '/settings', '/flashcard?wordIds=a'])('H1 %s without a session opens /login', (path) => {
  renderApp(path);

  expect(location()).toBe('/login');
});

test.each(['/', '/login'])('H2 %s with a session opens the active words page', async (path) => {
  localStorage.setItem(TOKEN_KEY, makeToken());
  renderApp(path);

  expect(await screen.findByRole('heading', { level: 1, name: 'Ephemeral' })).toBeInTheDocument();
  expect(location()).toBe('/active');
});

test('H3 an expired token is removed and /login opens', () => {
  localStorage.setItem(TOKEN_KEY, makeToken(-60));
  renderApp('/active');

  expect(location()).toBe('/login');
  expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
});

test('H4 a 401 answer ends the session and opens /login', async () => {
  localStorage.setItem(TOKEN_KEY, makeToken());
  mockApi({ 'GET /api/GetWordsByActive': { status: 401, body: { status: 401 } }, 'GET /api/GetCurrentUser': { body: USER } });
  renderApp('/active');

  await waitFor(() => expect(location()).toBe('/login'));
  expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
});

test('H5 an API call carries the Bearer token', async () => {
  const token = makeToken();
  localStorage.setItem(TOKEN_KEY, token);
  const api = mockApi({ 'GET /api/GetWordsByActive': { body: TWO_CARDS }, 'GET /api/GetCurrentUser': { body: USER } });
  renderApp('/active');

  await screen.findByRole('heading', { level: 1, name: 'Ephemeral' });

  expect(api.callsTo('GetWordsByActive')[0].headers.Authorization).toBe(`Bearer ${token}`);
});

test('H6 Log out removes the token and opens /login', async () => {
  localStorage.setItem(TOKEN_KEY, makeToken());
  renderApp('/active');
  await screen.findByRole('heading', { level: 1, name: 'Ephemeral' });

  fireEvent.click(screen.getByRole('button', { name: 'Open menu' }));
  fireEvent.click(screen.getByRole('menuitem', { name: 'Log out' }));

  expect(location()).toBe('/login');
  expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
});

test('H7 a notification click while logged out opens the same flashcards after the login', async () => {
  mockApi({ 'GET /api/GetCardWords': { body: TWO_CARDS }, 'GET /api/GetCurrentUser': { body: USER } });
  renderApp('/flashcard?wordIds=a,b');
  expect(location()).toBe('/login');

  postLoginMessage(makeToken());

  expect(await screen.findByText('Do you know this word?')).toBeInTheDocument();
  expect(location()).toBe('/flashcard?wordIds=a,b');
});
