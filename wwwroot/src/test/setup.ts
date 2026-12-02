import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach, beforeEach, vi } from 'vitest';
import { clearToken } from '../services/session_store';
import { logIn } from './session';

// Every test starts logged in; the login tests clear the token themselves.
beforeEach(() => {
  logIn();
});

afterEach(() => {
  clearToken();
  cleanup();
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
  vi.useRealTimers();
});
