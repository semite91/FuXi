// The session token of the logged-in user. It lives in localStorage, so a restart of the app keeps the session until
// the token expires or the user logs out. Components read it through useSession.
import { decodeBase64Url } from '../utils/base64_url';

export const TOKEN_KEY = 'fuxi-session-token';

const TOKEN_SEPARATOR = '.';
const PAYLOAD_INDEX = 1;
const MILLISECONDS_PER_SECOND = 1000;

interface TokenPayload {
  exp?: number;
}

const listeners = new Set<() => void>();

const notify = (): void => listeners.forEach((listener) => listener());

const readPayload = (token: string): TokenPayload | null => {
  try {
    const payload = token.split(TOKEN_SEPARATOR)[PAYLOAD_INDEX] ?? '';

    return JSON.parse(new TextDecoder().decode(decodeBase64Url(payload))) as TokenPayload;
  } catch {
    return null;
  }
};

const isExpired = (token: string): boolean => {
  const expiry = readPayload(token)?.exp;

  return typeof expiry !== 'number' || expiry * MILLISECONDS_PER_SECOND <= Date.now();
};

/** Removes the token and tells the app, which then opens the login page. */
export const clearToken = (): void => {
  if (localStorage.getItem(TOKEN_KEY) !== null) {
    localStorage.removeItem(TOKEN_KEY);
    notify();
  }
};

export const saveToken = (token: string): void => {
  localStorage.setItem(TOKEN_KEY, token);
  notify();
};

/** The token, or null when there is none or it has expired (an expired one is removed). */
export const readToken = (): string | null => {
  const token = localStorage.getItem(TOKEN_KEY);

  if (token === null) {
    return null;
  }

  if (isExpired(token)) {
    clearToken();
    return null;
  }

  return token;
};

/** Calls the listener each time the token is saved or removed; returns the function that stops listening. */
export const subscribeToSession = (listener: () => void): (() => void) => {
  listeners.add(listener);

  return () => listeners.delete(listener);
};
