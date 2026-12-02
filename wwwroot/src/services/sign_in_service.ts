// How the Settings page starts a Notion, Google Drive or Spotify sign-in: it asks the API, which knows the user, for the
// address of the source's sign-in page, then opens it in a new tab.
import { API_URL_KEY, createApiClient, errorMessageOf } from './api_client';
import { openSignIn } from './page_location';
import { showToast } from './toast_store';

interface SignInAddress {
  address: string;
}

const client = createApiClient(API_URL_KEY);

/** Opens the sign-in the path starts; a failed call shows an error toast. */
export const startSignIn = (path: string): void => {
  openSignIn(() => client.get<SignInAddress>(path)).catch((error: unknown) => showToast('error', errorMessageOf(error)));
};
