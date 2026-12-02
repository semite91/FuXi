// The logged-in user, read once when the app opens behind the login.
import { useEffect, useState } from 'react';
import { getCurrentUser, type CurrentUser } from '../services/auth_service';

export const useCurrentUser = (): CurrentUser | null => {
  const [user, setUser] = useState<CurrentUser | null>(null);

  useEffect(() => {
    let isCurrent = true;

    // A failure leaves the menu without the user; a refused token already sent the app to the login page.
    getCurrentUser()
      .then((loaded) => {
        if (isCurrent) {
          setUser(loaded);
        }
      })
      .catch(() => undefined);

    return () => {
      isCurrent = false;
    };
  }, []);

  return user;
};
