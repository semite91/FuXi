// Phase 11 section G7: the page the login pop-up ends on.
import { expect, test, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { clearToken, readToken } from '../services/session_store';
import * as pageLocation from '../services/page_location';
import { makeToken } from '../test/session';
import { mockApi } from '../test/api_mock';
import LoginCompletePage from './login_complete_page';
import App from '../app';

const TOKEN = makeToken();

const openComplete = () =>
  render(
    <MemoryRouter initialEntries={[`/login/complete#token=${TOKEN}`]}>
      <App />
    </MemoryRouter>,
  );

test('G7 the page posts the token to its opener with the app origin as target, then closes', () => {
  clearToken();
  const post = vi.fn();
  vi.stubGlobal('opener', { postMessage: post });
  const close = vi.spyOn(pageLocation, 'closeThisTab').mockImplementation(() => undefined);
  vi.spyOn(pageLocation, 'replaceAddress').mockImplementation(() => undefined);

  openComplete();

  expect(post).toHaveBeenCalledWith({ type: 'fuxi-login', token: TOKEN }, window.location.origin);
  expect(close).toHaveBeenCalled();
  expect(readToken()).toBeNull();
});

test('G7 without an opener the page saves the token and opens the active page', async () => {
  clearToken();
  mockApi({ 'GET /api/GetWordsByActive': { body: [] }, 'GET /api/GetCurrentUser': { body: { name: 'A', email: 'a@b.c', picture: null } } });
  vi.stubGlobal('opener', null);
  vi.spyOn(pageLocation, 'replaceAddress').mockImplementation(() => undefined);

  openComplete();

  expect(readToken()).toBe(TOKEN);
  expect(await screen.findByText('Keep working like this; there are no words to review at the moment.')).toBeInTheDocument();
});

test('G7 a page without a token opens the login page', () => {
  clearToken();
  vi.spyOn(pageLocation, 'replaceAddress').mockImplementation(() => undefined);

  render(
    <MemoryRouter initialEntries={['/login/complete']}>
      <LoginCompletePage />
    </MemoryRouter>,
  );

  expect(screen.getByRole('status')).toBeInTheDocument();
});
