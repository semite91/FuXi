// Whether a user is logged in. It changes when the token is saved or removed, or when another tab does either.
import { useSyncExternalStore } from 'react';
import { readToken, subscribeToSession, TOKEN_KEY } from '../services/session_store';

const STORAGE_EVENT = 'storage';

const subscribe = (onChange: () => void): (() => void) => {
  const stopListening = subscribeToSession(onChange);
  const onStorage = (event: StorageEvent) => {
    if (event.key === TOKEN_KEY || event.key === null) {
      onChange();
    }
  };
  window.addEventListener(STORAGE_EVENT, onStorage);

  return () => {
    stopListening();
    window.removeEventListener(STORAGE_EVENT, onStorage);
  };
};

export const useSession = (): { isLoggedIn: boolean } => ({
  isLoggedIn: useSyncExternalStore(subscribe, () => readToken() !== null),
});
