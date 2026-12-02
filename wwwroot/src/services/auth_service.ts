// The login: the API runs the Google login in a pop-up window and hands the session token back to this window.
import { API_URL_KEY, createApiClient } from './api_client';
import { openPopup } from './page_location';

const GOOGLE_LOGIN_START = '/api/GoogleLoginStart';
const GET_CURRENT_USER = '/api/GetCurrentUser';
const POPUP_NAME = 'fuxi-login';
const POPUP_WIDTH = 500;
const POPUP_HEIGHT = 650;

/** The message the pop-up posts to the window that opened it. */
export const LOGIN_MESSAGE_TYPE = 'fuxi-login';

export interface LoginMessage {
  type: typeof LOGIN_MESSAGE_TYPE;
  token: string;
}

export interface CurrentUser {
  name: string;
  email: string;
  picture: string | null;
  /** False for every user but the first: the RAG engine builds its one index from the first user's sources. */
  usesOwnSources: boolean;
}

const client = createApiClient(API_URL_KEY);

export const getCurrentUser = (): Promise<CurrentUser> => client.get(GET_CURRENT_USER);

/** Opens the Google login in a pop-up. False when the browser blocked it. */
export const openGoogleLogin = (): boolean => openPopup(client.url(GOOGLE_LOGIN_START), POPUP_NAME, POPUP_WIDTH, POPUP_HEIGHT) !== null;

/** The token of a login message from this app's own origin, or null for any other message. */
export const tokenOfLoginMessage = (event: MessageEvent<unknown>): string | null => {
  const data = event.data as Partial<LoginMessage> | null;

  if (event.origin !== window.location.origin || data?.type !== LOGIN_MESSAGE_TYPE || typeof data.token !== 'string') {
    return null;
  }

  return data.token;
};

/** Gives the token to the window that opened this pop-up. False when there is no such window. */
export const postTokenToOpener = (token: string): boolean => {
  if (window.opener === null) {
    return false;
  }

  const message: LoginMessage = { type: LOGIN_MESSAGE_TYPE, token };
  (window.opener as Window).postMessage(message, window.location.origin);

  return true;
};
