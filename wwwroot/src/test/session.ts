// A session token for tests. Its payload has only an expiry; the signature is not checked in the browser.
import { saveToken } from '../services/session_store';

const SECONDS_PER_DAY = 86400;
const HEADER = { alg: 'HS256', typ: 'JWT' };

const encode = (value: object): string => btoa(JSON.stringify(value)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');

/** A token that expires after the given seconds; a negative number gives an expired one. */
export const makeToken = (secondsToExpiry = SECONDS_PER_DAY): string =>
  `${encode(HEADER)}.${encode({ sub: 'user-of-a-test', exp: Math.floor(Date.now() / 1000) + secondsToExpiry })}.signature`;

/** Logs the test user in. */
export const logIn = (): void => saveToken(makeToken());
