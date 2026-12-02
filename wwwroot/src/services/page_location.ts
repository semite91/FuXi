// The browser address and windows. Kept apart so tests can replace it: jsdom cannot leave the page.

/** Loads another address in this tab. */
export const moveTo = (url: string): void => window.location.assign(url);

/** Opens an address in a new tab and leaves this one where it is. */
export const openInNewTab = (url: string): void => {
  window.open(url, '_blank');
};

/** Closes this tab. The browser allows it only for a tab the app opened itself; otherwise nothing happens. */
export const closeThisTab = (): void => window.close();

/**
 * Opens a sign-in in a new tab. The tab opens at once, while the click still counts, and goes to the address when
 * the API has given it; a browser would block a tab opened after the wait. A failed call closes the tab again.
 */
export const openSignIn = async (getAddress: () => Promise<{ address: string }>): Promise<void> => {
  const tab = window.open('', '_blank');

  try {
    const { address } = await getAddress();

    if (tab === null) {
      moveTo(address);
    } else {
      tab.opener = null;
      tab.location.href = address;
    }
  } catch (error) {
    tab?.close();
    throw error;
  }
};

/** Opens a small window, for a login that reports back with a message. Null when the browser blocks it. */
export const openPopup = (url: string, name: string, width: number, height: number): Window | null =>
  window.open(url, name, `popup=yes,width=${width},height=${height}`);

/** Replaces the address in the history, so the token in it is not kept. */
export const replaceAddress = (path: string): void => window.history.replaceState(null, '', path);
