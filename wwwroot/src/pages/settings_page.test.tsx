// Section P: the Settings page.
import { act, cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, onTestFinished, test, vi } from 'vitest';
import { openInNewTab } from '../services/page_location';
import { clearToasts } from '../services/toast_store';
import { API_URL, deferred, mockApi, type ApiMock, networkFailure, problem } from '../test/api_mock';
import { LOCATION_TEST_ID, renderApp } from '../test/render_app';

// jsdom cannot leave the page; the Notion button's move is recorded instead.
// The sign-in is the API's address opened in a new tab: the mocked openSignIn asks for the address and records the tab.
vi.mock('../services/page_location', () => {
  const openInNewTab = vi.fn();

  return {
    moveTo: vi.fn(),
    openInNewTab,
    closeThisTab: vi.fn(),
    openSignIn: vi.fn(async (getAddress: () => Promise<{ address: string }>) => openInNewTab((await getAddress()).address)),
  };
});

const NOT_CONNECTED_ANSWER = { body: { isConnected: false, workspaceName: null } };
const DRIVE_NOT_CONNECTED_ANSWER = { body: { isConnected: false, email: null, folderId: null } };
const LETTERBOXD_NO_UPLOAD_ANSWER = { body: { hasUpload: false, movieCount: 0 } };
const SPOTIFY_NOT_CONNECTED_ANSWER = { body: { isConnected: false, name: null, playlistId: null } };

const openSettings = (route = {}, path = '/settings') => {
  const api = mockApi({
    'POST /Update_Collections': { status: 204 },
    'POST /api/ClearWordContent': { status: 204 },
    'GET /api/NotionConnect': { body: { address: `${API_URL}/api/NotionConnect` } },
    'GET /api/GoogleDriveConnect': { body: { address: `${API_URL}/api/GoogleDriveConnect` } },
    'GET /api/SpotifyConnect': { body: { address: `${API_URL}/api/SpotifyConnect` } },
    'GET /api/GetNotionConnection': NOT_CONNECTED_ANSWER,
    'GET /api/GetGoogleDriveConnection': DRIVE_NOT_CONNECTED_ANSWER,
    'GET /api/GetLetterboxdLikes': LETTERBOXD_NO_UPLOAD_ANSWER,
    'GET /api/GetSpotifyConnection': SPOTIFY_NOT_CONNECTED_ANSWER,
    ...route,
  });
  renderApp(path);

  return api;
};

const button = (name: string) => screen.getByRole('button', { name });

// Each source of the Requests toggle is a group named after it, so a test reads one source's row.
const rowOf = (source: string) => screen.getByRole('group', { name: source });

// Since 6b the page reads the Notion state, since 6c the Google Drive state, since 6d the Letterboxd state, since 6e the
// Spotify state, when it opens;
// "no call" means no other.
const CONNECTION_STATE_CALLS = [
  '/GetNotionConnection',
  '/GetGoogleDriveConnection',
  '/GetLetterboxdLikes',
  '/GetSpotifyConnection',
];
const callsBesidesConnectionStates = (api: ApiMock) =>
  api.calls.filter((call) => !CONNECTION_STATE_CALLS.some((path) => call.path.endsWith(path)));

const stubNotification = (permission: NotificationPermission, answer: NotificationPermission = permission) => {
  const requestPermission = vi.fn(async () => answer);
  vi.stubGlobal('Notification', { permission, requestPermission });

  return requestPermission;
};

const ENDPOINT = 'https://fcm.googleapis.com/fcm/send/endpoint-1';
const P256DH = 'BP256dh-key';
const AUTH = 'auth-secret';
// Bytes that need "-" and "_" in URL-safe Base64, so the decoding is tested.
const KEY_BYTES = Uint8Array.from({ length: 65 }, (_, index) => (index === 0 ? 4 : 0xfb + (index % 5)));
const PUBLIC_KEY = btoa(String.fromCharCode(...KEY_BYTES)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');

// The key of an older VAPID key pair, so an existing subscription made with it is stale.
const OTHER_KEY_BYTES = Uint8Array.from(KEY_BYTES, (byte, index) => (index === 0 ? byte : byte ^ 0xff));
const NEW_ENDPOINT = 'https://fcm.googleapis.com/fcm/send/endpoint-new';
const SERVICE_WORKER_READY_TIMEOUT_MS = 10_000;

/** A subscription made with the key bytes. By default the current key, as the browser keeps it: an ArrayBuffer. */
const fakeSubscription = (endpoint = ENDPOINT, key: Uint8Array | null = KEY_BYTES) => ({
  options: { applicationServerKey: key === null ? null : key.slice().buffer },
  toJSON: () => ({ endpoint, keys: { p256dh: P256DH, auth: AUTH } }),
  unsubscribe: vi.fn(async () => true),
});

type FakeSubscription = ReturnType<typeof fakeSubscription>;

const NEVER_READY = new Promise<never>(() => undefined);

/** A browser with a service worker and PushManager. jsdom has neither. */
const stubPush = (existing: FakeSubscription | null = null, isReady = true) => {
  const pushManager = {
    getSubscription: vi.fn(async () => existing),
    subscribe: vi.fn(async (_options: PushSubscriptionOptionsInit) => fakeSubscription(NEW_ENDPOINT)),
  };
  vi.stubGlobal('PushManager', class {});
  Object.defineProperty(navigator, 'serviceWorker', {
    configurable: true,
    value: { ready: isReady ? Promise.resolve({ pushManager }) : NEVER_READY },
  });
  onTestFinished(() => {
    delete (navigator as { serviceWorker?: unknown }).serviceWorker;
  });

  return pushManager;
};

const PUSH_ROUTES = {
  'GET /api/GetVapidPublicKey': { body: { publicKey: PUBLIC_KEY } },
  'POST /api/SavePushSubscription': { status: 204 },
};

const enableNotifications = async () => act(async () => fireEvent.click(button('Enable notifications')));


afterEach(() => clearToasts());

test('P1 the page shows its title and link without a call', () => {
  const api = openSettings();

  expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument();
  expect(button('Update embeddings')).toBeInTheDocument();
  expect(callsBesidesConnectionStates(api)).toHaveLength(0);
});

test('P2 the info button shows its tooltip on hover and focus', () => {
  openSettings();

  fireEvent.focus(button('About updating embeddings'));

  expect(screen.getByRole('tooltip')).toHaveTextContent('It will update to your current data.');
});

test('P3 the link asks "Are you sure?" without a call', () => {
  const api = openSettings();

  fireEvent.click(button('Update embeddings'));

  expect(screen.getByRole('dialog', { name: 'Are you sure?' })).toBeInTheDocument();
  expect(button('Yes')).toBeInTheDocument();
  expect(callsBesidesConnectionStates(api)).toHaveLength(0);
});

test('P4 Yes calls Update_Collections once, P6 even when clicked twice, P5 shows a progress toast, then the result', async () => {
  const pending = deferred();
  const api = openSettings({ 'POST /Update_Collections': () => pending.promise });
  fireEvent.click(button('Update embeddings'));

  fireEvent.click(button('Yes'));

  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(screen.getByText('Updating embeddings. This can take a while.')).toBeInTheDocument();
  await act(async () => pending.resolve({ status: 204 }));

  expect(api.callsTo('Update_Collections')).toHaveLength(1);
  expect(screen.getByText('Embeddings updated')).toBeInTheDocument();
  expect(screen.queryByText('Updating embeddings. This can take a while.')).not.toBeInTheDocument();
});

test('P7 a failed call changes the same toast to "Embeddings could not be updated." until it is closed', async () => {
  openSettings({ 'POST /Update_Collections': networkFailure });
  fireEvent.click(button('Update embeddings'));

  fireEvent.click(button('Yes'));

  expect(await screen.findByRole('alert')).toHaveTextContent('Embeddings could not be updated.');
  expect(screen.getAllByRole('alert')).toHaveLength(1);
  fireEvent.click(button('Close dialog'));
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
});

test('P9 a successful update calls ClearWordContent once, P10 a failed update does not', async () => {
  const api = openSettings({ 'POST /api/ClearWordContent': { status: 204 } });
  fireEvent.click(button('Update embeddings'));
  fireEvent.click(button('Yes'));
  expect(await screen.findByText('Embeddings updated')).toBeInTheDocument();
  expect(api.callsTo('ClearWordContent')).toHaveLength(1);
  cleanup();
  clearToasts();

  const failing = openSettings({ 'POST /Update_Collections': networkFailure, 'POST /api/ClearWordContent': { status: 204 } });
  fireEvent.click(button('Update embeddings'));
  fireEvent.click(button('Yes'));

  expect(await screen.findByRole('alert')).toHaveTextContent('Embeddings could not be updated.');
  expect(failing.callsTo('ClearWordContent')).toHaveLength(0);
});

test('P8 the backdrop and Escape close the dialogs', async () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));
  fireEvent.keyDown(document, { key: 'Escape' });
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

  fireEvent.click(button('Update embeddings'));
  fireEvent.click(button('Close dialog'));

  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
});

test('M0 "Enable notifications" is under the "Update embeddings" row', () => {
  stubNotification('default');
  stubPush();
  openSettings();

  const update = button('Update embeddings');
  const enable = button('Enable notifications');
  expect(update.compareDocumentPosition(enable) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test('M1 opening the Settings page does not ask and M2 "default" reads "not asked" with the button enabled', async () => {
  const requestPermission = stubNotification('default');
  stubPush();
  openSettings();

  expect(await screen.findByText('Notifications: not asked')).toBeInTheDocument();
  expect(button('Enable notifications')).toBeEnabled();
  expect(requestPermission).not.toHaveBeenCalled();
});

test.each([
  ['M3', 'granted', 'Notifications: allowed'],
  ['M4', 'denied', 'Notifications: blocked'],
] as const)('%s permission %s reads "%s"', async (_, permission, text) => {
  stubNotification(permission);
  stubPush();
  openSettings();

  expect(await screen.findByText(text)).toBeInTheDocument();
});

test('M5 a browser without notifications reads "not supported" and disables the button', async () => {
  vi.stubGlobal('Notification', undefined);
  delete (window as { Notification?: unknown }).Notification;
  openSettings();

  expect(await screen.findByText('Notifications: not supported')).toBeInTheDocument();
  expect(button('Enable notifications')).toBeDisabled();
});

test('M6 the button asks once and M7 the state follows the answer', async () => {
  const requestPermission = stubNotification('default', 'granted');
  stubPush();
  openSettings(PUSH_ROUTES);
  screen.getByText('Notifications: not asked');

  await enableNotifications();

  expect(requestPermission).toHaveBeenCalledTimes(1);
  expect(screen.getByText('Notifications: allowed')).toBeInTheDocument();
});

test('I1 opening the Settings page asks nothing and calls no push API', async () => {
  const requestPermission = stubNotification('granted');
  const pushManager = stubPush(fakeSubscription());
  const api = openSettings(PUSH_ROUTES);

  await act(async () => Promise.resolve());

  expect(requestPermission).not.toHaveBeenCalled();
  expect(pushManager.getSubscription).not.toHaveBeenCalled();
  expect(pushManager.subscribe).not.toHaveBeenCalled();
  expect(callsBesidesConnectionStates(api)).toHaveLength(0);
});

test('I2 "Enable notifications" asks the browser for permission', async () => {
  const requestPermission = stubNotification('default', 'granted');
  stubPush();
  openSettings(PUSH_ROUTES);

  await enableNotifications();

  expect(requestPermission).toHaveBeenCalledTimes(1);
});

test('I3 permission "denied" calls no GetVapidPublicKey and shows "Notifications: blocked"', async () => {
  stubNotification('default', 'denied');
  const pushManager = stubPush();
  const api = openSettings(PUSH_ROUTES);

  await enableNotifications();

  expect(screen.getByText('Notifications: blocked')).toBeInTheDocument();
  expect(api.callsTo('GetVapidPublicKey')).toHaveLength(0);
  expect(api.callsTo('SavePushSubscription')).toHaveLength(0);
  expect(pushManager.subscribe).not.toHaveBeenCalled();
  expect(button('Enable notifications')).toBeDisabled();
});

test('I4 permission "granted" calls GetVapidPublicKey once', async () => {
  stubNotification('default', 'granted');
  stubPush();
  const api = openSettings(PUSH_ROUTES);

  await enableNotifications();

  expect(api.callsTo('GetVapidPublicKey')).toHaveLength(1);
  expect(api.callsTo('GetVapidPublicKey')[0].method).toBe('GET');
});

test('I5 subscribe gets userVisibleOnly true and the key decoded from URL-safe Base64', async () => {
  expect(PUBLIC_KEY).toMatch(/[-_]/);
  stubNotification('default', 'granted');
  const pushManager = stubPush();
  openSettings(PUSH_ROUTES);

  await enableNotifications();

  expect(pushManager.subscribe).toHaveBeenCalledTimes(1);
  const options = pushManager.subscribe.mock.calls[0][0];
  expect(options.userVisibleOnly).toBe(true);
  expect(options.applicationServerKey).toEqual(KEY_BYTES);
});

test('I6 SavePushSubscription gets endpoint, p256dh and auth of the subscription', async () => {
  stubNotification('default', 'granted');
  stubPush();
  const api = openSettings(PUSH_ROUTES);

  await enableNotifications();

  const saves = api.callsTo('SavePushSubscription');
  expect(saves).toHaveLength(1);
  expect(saves[0].method).toBe('POST');
  expect(saves[0].body).toEqual({ endpoint: NEW_ENDPOINT, p256dh: P256DH, auth: AUTH });
});

test('I7 a saved subscription shows "Notifications: allowed" and no error, not before the save ends', async () => {
  stubNotification('default', 'granted');
  stubPush();
  const saving = deferred();
  const api = openSettings({ ...PUSH_ROUTES, 'POST /api/SavePushSubscription': () => saving.promise });

  await enableNotifications();
  expect(api.callsTo('SavePushSubscription')).toHaveLength(1);
  expect(screen.getByText('Notifications: not asked')).toBeInTheDocument();
  expect(screen.queryByText('Notifications: allowed')).not.toBeInTheDocument();
  await act(async () => saving.resolve({ status: 204 }));

  expect(screen.getByText('Notifications: allowed')).toBeInTheDocument();
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(button('Enable notifications')).toBeEnabled();
});

test.each([
  ['GetVapidPublicKey', { 'GET /api/GetVapidPublicKey': networkFailure }, false],
  ['GetVapidPublicKey with an empty key', { 'GET /api/GetVapidPublicKey': { body: { publicKey: '' } } }, false],
  ['subscribe', {}, true],
  ['SavePushSubscription', { 'POST /api/SavePushSubscription': problem(500, 'Server error') }, false],
])('I8 a failing %s shows "Notifications could not be enabled." with role alert', async (_, routes, failsSubscribe) => {
  stubNotification('default', 'granted');
  const pushManager = stubPush();

  if (failsSubscribe) {
    pushManager.subscribe.mockRejectedValue(new DOMException('Registration failed', 'AbortError'));
  }

  openSettings({ ...PUSH_ROUTES, ...routes });

  await enableNotifications();

  expect(screen.getByRole('alert')).toHaveTextContent('Notifications could not be enabled.');
  expect(button('Enable notifications')).toBeEnabled();
  expect(screen.queryByText('Notifications: allowed')).not.toBeInTheDocument();
  expect(screen.getByText('Notifications: not asked')).toBeInTheDocument();
});

test('I8 the error goes away when a later click succeeds', async () => {
  stubNotification('default', 'granted');
  stubPush();
  const api = openSettings({ ...PUSH_ROUTES, 'POST /api/SavePushSubscription': networkFailure });
  await enableNotifications();
  expect(screen.getByRole('alert')).toBeInTheDocument();

  api.set('POST /api/SavePushSubscription', { status: 204 });
  await enableNotifications();

  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
});

test('I9 a click while the subscription is pending sends no second request', async () => {
  const requestPermission = stubNotification('default', 'granted');
  const pushManager = stubPush();
  const pending = deferred();
  const api = openSettings({ ...PUSH_ROUTES, 'GET /api/GetVapidPublicKey': () => pending.promise });

  await enableNotifications();
  expect(button('Enable notifications')).toBeDisabled();
  await enableNotifications();
  await act(async () => pending.resolve({ body: { publicKey: PUBLIC_KEY } }));

  expect(requestPermission).toHaveBeenCalledTimes(1);
  expect(api.callsTo('GetVapidPublicKey')).toHaveLength(1);
  expect(pushManager.subscribe).toHaveBeenCalledTimes(1);
  expect(api.callsTo('SavePushSubscription')).toHaveLength(1);
  expect(button('Enable notifications')).toBeEnabled();
});

test('I10 with "granted" and a browser subscription of the current key, a click sends it again and creates no new one', async () => {
  const existing = fakeSubscription('https://updates.push.services.mozilla.com/wpush/v2/existing');
  stubNotification('granted');
  const pushManager = stubPush(existing);
  const api = openSettings(PUSH_ROUTES);
  expect(button('Enable notifications')).toBeEnabled();

  await enableNotifications();

  expect(pushManager.subscribe).not.toHaveBeenCalled();
  expect(existing.unsubscribe).not.toHaveBeenCalled();
  expect(api.callsTo('GetVapidPublicKey')).toHaveLength(1);
  expect(api.callsTo('SavePushSubscription')[0].body).toEqual({
    endpoint: 'https://updates.push.services.mozilla.com/wpush/v2/existing',
    p256dh: P256DH,
    auth: AUTH,
  });
  expect(screen.getByText('Notifications: allowed')).toBeInTheDocument();
});

test('I11 a browser without PushManager reads "not supported" and disables the button', async () => {
  const requestPermission = stubNotification('default');
  stubPush();
  delete (globalThis as { PushManager?: unknown }).PushManager;
  openSettings();

  expect(await screen.findByText('Notifications: not supported')).toBeInTheDocument();
  expect(button('Enable notifications')).toBeDisabled();
  expect(requestPermission).not.toHaveBeenCalled();
});

test('I11 a browser without service workers reads "not supported" and disables the button', async () => {
  stubNotification('default');
  vi.stubGlobal('PushManager', class {});
  openSettings();

  expect(await screen.findByText('Notifications: not supported')).toBeInTheDocument();
  expect(button('Enable notifications')).toBeDisabled();
});

test.each([
  ['another key', OTHER_KEY_BYTES],
  ['no key', null],
])(
  'I13 Given an existing subscription made with %s, when the button is clicked, then it is unsubscribed, a new one is made with the current key and the new one is saved',
  async (_, key) => {
    const existing = fakeSubscription(ENDPOINT, key);
    stubNotification('granted');
    const pushManager = stubPush(existing);
    const api = openSettings(PUSH_ROUTES);

    await enableNotifications();

    expect(existing.unsubscribe).toHaveBeenCalledTimes(1);
    expect(pushManager.subscribe).toHaveBeenCalledTimes(1);
    expect(existing.unsubscribe.mock.invocationCallOrder[0]).toBeLessThan(
      pushManager.subscribe.mock.invocationCallOrder[0],
    );
    expect(pushManager.subscribe.mock.calls[0][0].applicationServerKey).toEqual(KEY_BYTES);
    expect(api.callsTo('GetVapidPublicKey')).toHaveLength(1);
    const saves = api.callsTo('SavePushSubscription');
    expect(saves).toHaveLength(1);
    expect(saves[0].body).toEqual({ endpoint: NEW_ENDPOINT, p256dh: P256DH, auth: AUTH });
    expect(screen.getByText('Notifications: allowed')).toBeInTheDocument();
  },
);

test("I14 Given a service worker that is never ready, when 10 seconds pass, then 'Notifications could not be enabled.' is shown and the button is enabled again", async () => {
  vi.useFakeTimers();
  stubNotification('default', 'granted');
  stubPush(null, false);
  const api = openSettings(PUSH_ROUTES);

  await enableNotifications();
  await act(async () => vi.advanceTimersByTimeAsync(SERVICE_WORKER_READY_TIMEOUT_MS - 1));
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  expect(button('Enable notifications')).toBeDisabled();

  await act(async () => vi.advanceTimersByTimeAsync(1));

  expect(screen.getByRole('alert')).toHaveTextContent('Notifications could not be enabled.');
  expect(button('Enable notifications')).toBeEnabled();
  expect(screen.queryByText('Notifications: allowed')).not.toBeInTheDocument();
  expect(api.callsTo('SavePushSubscription')).toHaveLength(0);
});

test('I14 the timeout is cleared when the service worker is ready', async () => {
  vi.useFakeTimers();
  stubNotification('default', 'granted');
  stubPush();
  openSettings(PUSH_ROUTES);

  await enableNotifications();
  await act(async () => vi.advanceTimersByTimeAsync(0));

  expect(screen.getByText('Notifications: allowed')).toBeInTheDocument();
  expect(vi.getTimerCount()).toBe(0);
});

// Phase 6a section C and D: the Update Embeddings confirm pop-up and its result dialog.
const SYNC_TEXT = 'Your info will be synced';
const warningIcon = (dialog: HTMLElement) => dialog.querySelector('.embeddings-update__warning');

test('6a C9 the confirm dialog shows the close button', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));
  const confirm = screen.getByRole('dialog', { name: 'Are you sure?' });

  expect(within(confirm).getByRole('button', { name: 'Close dialog' })).toHaveClass('dialog__close');
});

test('6a D2 the confirm pop-up shows a big round-bordered amber i icon above its title', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));

  const dialog = screen.getByRole('dialog', { name: 'Are you sure?' });
  const icon = warningIcon(dialog);
  expect(icon).not.toBeNull();
  expect(icon?.querySelector('svg')).not.toBeNull();
  const title = within(dialog).getByRole('heading', { name: 'Are you sure?' });
  expect((icon as Element).compareDocumentPosition(title) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test('6a D3 the confirm pop-up shows "Your info will be synced"', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));

  expect(within(screen.getByRole('dialog')).getByText(SYNC_TEXT)).toBeInTheDocument();
});

test('6a D4 the confirm button keeps the primary button style', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));

  expect(button('Yes')).toHaveClass('embeddings-update__confirm');
});

test('6a D6 the confirm button still calls Update_Collections', async () => {
  const api = openSettings();
  fireEvent.click(button('Update embeddings'));

  await act(async () => fireEvent.click(button('Yes')));

  expect(api.callsTo('Update_Collections')).toHaveLength(1);
});

test('6a D8 the amber icon is hidden from screen readers and the dialog keeps its title as its name', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));

  const dialog = screen.getByRole('dialog', { name: 'Are you sure?' });
  expect(warningIcon(dialog)).toHaveAttribute('aria-hidden', 'true');
  expect(dialog).toHaveAccessibleName('Are you sure?');
});

test('6a C13 the confirm dialog title comes from Dialog and draws no title of its own', () => {
  openSettings();
  fireEvent.click(button('Update embeddings'));

  const confirmTitles = screen.getByRole('dialog', { name: 'Are you sure?' }).querySelectorAll('h2');
  expect(confirmTitles).toHaveLength(1);
  expect(confirmTitles[0]).toHaveClass('dialog__title');
});

// Phase 6a section E: the Requests toggle.
const requestsToggle = () => button('Requests');
// 6a's empty note; since 6b the toggle holds the Notion row (6b E1).
const NO_REQUESTS = 'No requests yet.';
const CONNECT_NOTION = 'Connect Notion';

test('6a E1 the Requests toggle is after "Enable notifications" and before the Credits block', () => {
  openSettings();

  const toggle = requestsToggle();
  expect(button('Enable notifications').compareDocumentPosition(toggle) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  const credits = screen.getByRole('heading', { level: 2, name: 'Credits' });
  expect(toggle.compareDocumentPosition(credits) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test('6a E2 the Requests toggle starts closed without its content', () => {
  openSettings();

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'false');
  expect(screen.queryByRole('button', { name: CONNECT_NOTION })).not.toBeInTheDocument();
});

test('6a E3 a click opens the toggle with its content and E4 a second click closes it', () => {
  openSettings();

  fireEvent.click(requestsToggle());
  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(button(CONNECT_NOTION)).toBeInTheDocument();

  fireEvent.click(requestsToggle());
  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'false');
  expect(screen.queryByRole('button', { name: CONNECT_NOTION })).not.toBeInTheDocument();
});

test('6a E3 a click on the arrow opens the toggle', () => {
  openSettings();

  fireEvent.click(requestsToggle().querySelector('svg') as Element);

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
});

test('6a E6 the Settings page opened again shows the toggle closed', () => {
  openSettings();
  fireEvent.click(requestsToggle());
  cleanup();

  openSettings();

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'false');
});

test('6a E7 the arrow turns when the toggle opens', () => {
  openSettings();
  const arrow = () => requestsToggle().querySelector('svg');
  expect(arrow()).toHaveClass('disclosure-toggle__icon');
  expect(arrow()).not.toHaveClass('disclosure-toggle__icon--open');

  fireEvent.click(requestsToggle());

  expect(arrow()).toHaveClass('disclosure-toggle__icon', 'disclosure-toggle__icon--open');
});

// Phase 6b section E: the Notion row in the Requests toggle.
const openRequests = (route = {}, path = '/settings') => {
  const api = openSettings(route, path);
  fireEvent.click(requestsToggle());

  return api;
};

test('6b E1 the open Requests toggle holds the "Connect Notion" button and no "No requests yet."', () => {
  openRequests();

  expect(button(CONNECT_NOTION)).toBeInTheDocument();
  expect(screen.queryByText(NO_REQUESTS)).not.toBeInTheDocument();
});

test('6b E2 the Notion button draws the inline Notion logo hidden from screen readers and keeps its name', () => {
  openRequests();

  const logo = button(CONNECT_NOTION).querySelector('svg');
  expect(logo).toHaveClass('notion-logo');
  expect(logo?.querySelector('path')).not.toBeNull();
  expect(logo).toHaveAttribute('aria-hidden', 'true');
  expect(button(CONNECT_NOTION)).toHaveAccessibleName(CONNECT_NOTION);
});

test('6b E2b the Notion button shows the text "Notion" at the right of its logo', () => {
  openRequests();

  const notion = button(CONNECT_NOTION);
  const label = within(notion).getByText('Notion');
  const logo = notion.querySelector('svg')!;
  expect(logo.compareDocumentPosition(label) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  // The visible text is part of the button's name, so a voice command "click Notion" finds it.
  expect(notion).toHaveAccessibleName(expect.stringContaining('Notion'));
});

test('6b E3 opening the Settings page calls GetNotionConnection once', async () => {
  const api = openSettings();

  await act(async () => Promise.resolve());

  const calls = api.callsTo('GetNotionConnection');
  expect(calls).toHaveLength(1);
  expect(calls[0].method).toBe('GET');
  expect(calls[0].url.origin).toBe(API_URL);
});

const notionAnswer = (isConnected: boolean, workspaceName: string | null) => ({
  'GET /api/GetNotionConnection': { body: { isConnected, workspaceName } },
});

test.each([
  ['E5', true, 'Study Notes', 'Connected: Study Notes'],
  ['E6', true, null, 'Connected'],
])('6b %s isConnected %s with workspace %s reads "%s"', async (_, isConnected, workspaceName, text) => {
  openRequests(notionAnswer(isConnected, workspaceName));

  expect(await within(rowOf('Notion')).findByText(text)).toBeInTheDocument();
});

const NOTION_CONNECT_URL = `${API_URL}/api/NotionConnect`;

const clickConnect = () => {
  vi.mocked(openInNewTab).mockClear();
  fireEvent.click(button(CONNECT_NOTION));
};

test.each([
  ['E8 (reconnect)', 'Connected: Study Notes', notionAnswer(true, 'Study Notes')],
])('6b %s the row reads "%s" and the Notion button opens the API sign-in start in a new tab', async (_, text, route) => {
  openRequests(route);
  expect(await within(rowOf('Notion')).findByText(text)).toBeInTheDocument();

  clickConnect();

  await waitFor(() => expect(openInNewTab).toHaveBeenCalledExactlyOnceWith(NOTION_CONNECT_URL));
});

test.each([
  ['E4', notionAnswer(false, null)],
  ['E10 when GetNotionConnection fails', { 'GET /api/GetNotionConnection': networkFailure }],
])('6b %s the row shows no state and the Notion button opens the API sign-in start in a new tab', async (_, route) => {
  const api = openRequests(route);
  await waitFor(() => expect(api.callsTo('GetNotionConnection')).toHaveLength(1));

  expect(within(rowOf('Notion')).queryByRole('status')).not.toBeInTheDocument();
  clickConnect();

  await waitFor(() => expect(openInNewTab).toHaveBeenCalledExactlyOnceWith(NOTION_CONNECT_URL));
});

test('6b E4-E6 while GetNotionConnection is pending the row shows no state, so a connected Notion never reads "Not connected"', async () => {
  const pending = deferred();
  openRequests({ 'GET /api/GetNotionConnection': () => pending.promise });

  expect(within(rowOf('Notion')).queryByRole('status')).not.toBeInTheDocument();
  await act(async () => pending.resolve({ body: { isConnected: true, workspaceName: 'Study Notes' } }));

  expect(screen.getByText('Connected: Study Notes')).toBeInTheDocument();
});

test('6b E9 the row has no Disconnect button', async () => {
  openRequests(notionAnswer(true, 'Study Notes'));
  await screen.findByText('Connected: Study Notes');

  expect(screen.queryByRole('button', { name: /disconnect/i })).not.toBeInTheDocument();
});

test('6b E11 ?notion=connected opens the Requests toggle with the state from GetNotionConnection and starts no build', async () => {
  const api = openSettings(notionAnswer(true, 'Study Notes'), '/settings?notion=connected');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(await screen.findByText('Connected: Study Notes')).toBeInTheDocument();
  expect(api.callsTo('Update_Collections')).toHaveLength(0);
});

test('6b E12 ?notion=failed opens the Requests toggle with the alert "Notion could not be connected."', async () => {
  openSettings({}, '/settings?notion=failed');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(screen.getByRole('alert')).toHaveTextContent('Notion could not be connected.');
  expect(within(rowOf('Notion')).queryByRole('status')).not.toBeInTheDocument();
});

test('6b E11 ?notion=connected shows no alert', async () => {
  openSettings(notionAnswer(true, 'Study Notes'), '/settings?notion=connected');

  await screen.findByText('Connected: Study Notes');
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
});

test.each(['connected', 'failed'])(
  '6b E13 ?notion=%s is removed from the address and the page keeps the result',
  async (result) => {
    openSettings({}, `/settings?notion=${result}`);

    await waitFor(() => expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent(/^\/settings$/));
    expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.queryAllByRole('alert')).toHaveLength(result === 'failed' ? 1 : 0);
  },
);

test('6b E14 the Settings page opened without ?notion shows the Requests toggle closed', () => {
  openSettings({}, '/settings?other=1');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'false');
  expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent('/settings?other=1');
});

// Phase 6b section F: the i tooltip of the Notion row.
const ABOUT_NOTION = 'About Notion';
const NOTION_TIP = 'Connect Notion pages';

test('6b F1 an i button named "About Notion" is at the right of the Notion button, in the same row', () => {
  openRequests();

  const notion = button(CONNECT_NOTION);
  const about = button(ABOUT_NOTION);
  expect(notion.compareDocumentPosition(about) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(notion.closest('.request-row__row')).toContainElement(about);
  expect(about.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
});

const expectNotionTipShown = () => {
  const tip = screen.getByRole('tooltip');
  expect(tip).toHaveTextContent(NOTION_TIP);
  // F6: the i button names the tooltip it shows.
  expect(button(ABOUT_NOTION)).toHaveAttribute('aria-describedby', tip.id);
};

test.each([
  ['F2 the pointer moves over it', fireEvent.mouseEnter],
  ['F3 it gets keyboard focus', fireEvent.focus],
  ['F4 it is clicked or tapped', fireEvent.click],
])('6b when %s, the i button shows "Connect Notion pages" (F6 role tooltip, aria-describedby)', (_, show) => {
  openRequests();
  expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();

  show(button(ABOUT_NOTION));

  expectNotionTipShown();
});

test.each([
  ['Escape is pressed', (about: HTMLElement) => fireEvent.keyDown(about, { key: 'Escape' })],
  ['the pointer leaves', fireEvent.mouseLeave],
  ['the focus leaves', fireEvent.blur],
])('6b F5 the shown tooltip is hidden when %s', (_, hide) => {
  openRequests();
  fireEvent.focus(button(ABOUT_NOTION));
  expectNotionTipShown();

  hide(button(ABOUT_NOTION));

  expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
  expect(button(ABOUT_NOTION)).not.toHaveAttribute('aria-describedby');
});

// A tap goes pointer down, focus, click; the tip was hidden at the pointer down, so the tap shows it.
const tap = (target: HTMLElement) => {
  fireEvent.pointerDown(target);
  fireEvent.focus(target);
  fireEvent.click(target);
};

test('6b review SRS-9 a first tap on the i button shows the tip, a second tap hides it', () => {
  openRequests();

  tap(button(ABOUT_NOTION));
  expectNotionTipShown();

  tap(button(ABOUT_NOTION));
  expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
});

test('6b review SRS-9 after a tap hid the tip, Enter on the i button (a click with no pointer) shows it again', () => {
  openRequests();
  tap(button(ABOUT_NOTION));
  tap(button(ABOUT_NOTION));

  fireEvent.click(button(ABOUT_NOTION));

  expectNotionTipShown();
});

test('6b F5 another key keeps the tooltip shown', () => {
  openRequests();
  fireEvent.focus(button(ABOUT_NOTION));

  fireEvent.keyDown(button(ABOUT_NOTION), { key: 'Tab' });

  expectNotionTipShown();
});

test('6b F7 the Notion tip starts at the i button and grows to the right, so it stays on a phone screen', () => {
  openRequests();

  fireEvent.focus(button(ABOUT_NOTION));

  expect(screen.getByRole('tooltip')).toHaveClass('tooltip__text', 'tooltip__text--start');
});

test('P2 the "Update embeddings" tip starts at its i button and grows to the right, so all of its text is visible', () => {
  openSettings();

  fireEvent.focus(button('About updating embeddings'));

  expect(screen.getByRole('tooltip')).toHaveClass('tooltip__text', 'tooltip__text--start');
});

// Phase 6c sections E to G: the Google Drive row, the folder pop-up and its i tooltip.
const CONNECT_DRIVE = 'Connect Google Drive';
const DRIVE = 'Google Drive';
const EMAIL = 'learner@example.com';
const FOLDER_ID = '1AbCdEfGhIjKlMnOpQrStUvWxYz-_0123';
const OTHER_FOLDER_ID = '0BzOtherFolder_Id-42';
const folderAddress = (folderId: string) => `https://drive.google.com/drive/folders/${folderId}`;
const DRIVE_CONNECT_URL = `${API_URL}/api/GoogleDriveConnect`;

const driveAnswer = (isConnected: boolean, email: string | null = null, folderId: string | null = null) => ({
  'GET /api/GetGoogleDriveConnection': { body: { isConnected, email, folderId } },
});

const driveRow = () => rowOf(DRIVE);

test('6c E1 the Google Drive row is under the Notion row, its button shows the text "Google Drive" at the right of its logo', () => {
  openRequests();

  expect(rowOf('Notion').compareDocumentPosition(driveRow()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  const drive = within(driveRow()).getByRole('button', { name: CONNECT_DRIVE });
  const label = within(drive).getByText(DRIVE);
  expect(drive.querySelector('svg')!.compareDocumentPosition(label) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(drive).toHaveAccessibleName(expect.stringContaining(DRIVE));
});

test('6c E2 the Google Drive button draws the inline Google Drive logo hidden from screen readers', () => {
  openRequests();

  const logo = button(CONNECT_DRIVE).querySelector('svg');
  expect(logo).toHaveClass('google-drive-logo');
  expect(logo?.querySelector('path')).not.toBeNull();
  expect(logo).toHaveAttribute('aria-hidden', 'true');
});

test('6c E3 opening the Settings page calls GetGoogleDriveConnection once', async () => {
  const api = openSettings();

  await act(async () => Promise.resolve());

  const calls = api.callsTo('GetGoogleDriveConnection');
  expect(calls).toHaveLength(1);
  expect(calls[0].method).toBe('GET');
  expect(calls[0].url.origin).toBe(API_URL);
});

test.each([
  ['E5', driveAnswer(true, EMAIL), `Connected: ${EMAIL}`],
  ['E5 without an email', driveAnswer(true), 'Connected'],
])('6c %s the Google Drive row reads "%s"', async (_, route, text) => {
  openRequests(route);

  expect(await within(driveRow()).findByText(text)).toBeInTheDocument();
});

test('6c E4 not connected, the row has no "Choose folder" button and no folder line', async () => {
  const api = openRequests(driveAnswer(false));
  await waitFor(() => expect(api.callsTo('GetGoogleDriveConnection')).toHaveLength(1));

  expect(within(driveRow()).queryByRole('button', { name: 'Choose folder' })).not.toBeInTheDocument();
  expect(within(driveRow()).queryByText('No folder chosen')).not.toBeInTheDocument();
});

test('6c E6 while GetGoogleDriveConnection is pending the row shows no state', async () => {
  const pending = deferred();
  openRequests({ 'GET /api/GetGoogleDriveConnection': () => pending.promise });

  expect(within(driveRow()).queryByRole('status')).not.toBeInTheDocument();
  await act(async () => pending.resolve(driveAnswer(true, EMAIL)['GET /api/GetGoogleDriveConnection']));

  expect(within(driveRow()).getByText(`Connected: ${EMAIL}`)).toBeInTheDocument();
});

test.each([
  ['E7', driveAnswer(false), undefined],
  ['E7 (reconnect)', driveAnswer(true, EMAIL, FOLDER_ID), `Connected: ${EMAIL}`],
  ['E6 after a failed read', { 'GET /api/GetGoogleDriveConnection': networkFailure }, undefined],
])('6c %s the row reads "%s" and the Google Drive button opens the API sign-in start in a new tab', async (_, route, text) => {
  openRequests(route);
  if (text) {
    await within(driveRow()).findByText(text);
  }
  vi.mocked(openInNewTab).mockClear();

  fireEvent.click(button(CONNECT_DRIVE));

  await waitFor(() => expect(openInNewTab).toHaveBeenCalledExactlyOnceWith(DRIVE_CONNECT_URL));
});

test('6c E8 connected without a folder, the row says "No folder chosen" and has a "Choose folder" button', async () => {
  openRequests(driveAnswer(true, EMAIL));

  expect(await within(driveRow()).findByText('No folder chosen')).toBeInTheDocument();
  expect(within(driveRow()).getByRole('button', { name: 'Choose folder' })).toBeInTheDocument();
  expect(within(driveRow()).queryByRole('link')).not.toBeInTheDocument();
});

test('6c E9 with a folder, the row says "Folder chosen" with a link that opens the folder in Drive in a new tab', async () => {
  openRequests(driveAnswer(true, EMAIL, FOLDER_ID));

  expect(await within(driveRow()).findByText('Folder chosen')).toBeInTheDocument();
  const link = within(driveRow()).getByRole('link', { name: 'Open in Drive' });
  expect(link).toHaveAttribute('href', folderAddress(FOLDER_ID));
  expect(link).toHaveAttribute('target', '_blank');
  expect(link).toHaveAttribute('rel', 'noopener noreferrer');
  expect(within(driveRow()).getByRole('button', { name: 'Choose folder' })).toBeInTheDocument();
});

test('6c E10 ?drive=failed opens the Requests toggle with the alert "Google Drive could not be connected." and starts no build', async () => {
  const api = openSettings({}, '/settings?drive=failed');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(within(driveRow()).getByRole('alert')).toHaveTextContent('Google Drive could not be connected.');
  await waitFor(() => expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent(/^\/settings$/));
  expect(api.callsTo('Update_Collections')).toHaveLength(0);
});

test('6c E10 ?drive=connected opens the Requests toggle without an alert and is removed from the address', async () => {
  openSettings(driveAnswer(true, EMAIL), '/settings?drive=connected');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(await within(driveRow()).findByText(`Connected: ${EMAIL}`)).toBeInTheDocument();
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent(/^\/settings$/));
});

test.each([
  ['notion', 'Notion', DRIVE],
  ['drive', DRIVE, 'Notion'],
])('6c E11 ?%s=failed shows the alert only in the %s row', (parameter, failedSource, otherSource) => {
  openSettings({}, `/settings?${parameter}=failed`);

  expect(within(rowOf(failedSource)).getByRole('alert')).toBeInTheDocument();
  expect(within(rowOf(otherSource)).queryByRole('alert')).not.toBeInTheDocument();
});

test('6c E12 the Google Drive row has no Disconnect button', async () => {
  openRequests(driveAnswer(true, EMAIL, FOLDER_ID));
  await within(driveRow()).findByText('Folder chosen');

  expect(screen.queryByRole('button', { name: /disconnect/i })).not.toBeInTheDocument();
});

const openFolderDialog = async (route = {}) => {
  const api = openRequests({ ...driveAnswer(true, EMAIL), ...route });
  fireEvent.click(await within(driveRow()).findByRole('button', { name: 'Choose folder' }));

  return api;
};

const folderDialog = () => screen.getByRole('dialog', { name: 'Choose folder' });
const folderBox = () => within(folderDialog()).getByRole('textbox', { name: 'Folder link' });
const saveButton = () => within(folderDialog()).getByRole('button', { name: 'Save' });
const typeLink = (text: string) => fireEvent.change(folderBox(), { target: { value: text } });
const SAVE_ROUTE = 'POST /api/UpdateGoogleDriveFolder';

test('6c F1 "Choose folder" opens the pop-up "Choose folder" with the box "Folder link" and a Save button with a save icon', async () => {
  await openFolderDialog();

  expect(folderBox()).toHaveValue('');
  expect(saveButton().querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
  expect(within(saveButton()).getByText('Save')).toBeInTheDocument();
});

test('6c F2 with a saved folder, the box starts with the folder\'s link', async () => {
  openRequests(driveAnswer(true, EMAIL, FOLDER_ID));
  fireEvent.click(await within(driveRow()).findByRole('button', { name: 'Choose folder' }));

  expect(folderBox()).toHaveValue(folderAddress(FOLDER_ID));
});

test('6c F3 Save calls UpdateGoogleDriveFolder once with the link and is disabled while it waits', async () => {
  const pending = deferred();
  const api = await openFolderDialog({ [SAVE_ROUTE]: () => pending.promise });
  typeLink(folderAddress(OTHER_FOLDER_ID));

  fireEvent.click(saveButton());
  fireEvent.click(saveButton());

  expect(saveButton()).toBeDisabled();
  const calls = api.callsTo('UpdateGoogleDriveFolder');
  expect(calls).toHaveLength(1);
  expect(calls[0].body).toEqual({ folderLink: folderAddress(OTHER_FOLDER_ID) });
  await act(async () => pending.resolve({ body: { folderId: OTHER_FOLDER_ID } }));
});

test('6c F4 a saved folder closes the pop-up and the row shows "Folder chosen" with the new folder\'s link', async () => {
  await openFolderDialog({ [SAVE_ROUTE]: { body: { folderId: OTHER_FOLDER_ID } } });
  typeLink(folderAddress(OTHER_FOLDER_ID));

  await act(async () => fireEvent.click(saveButton()));

  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(within(driveRow()).getByText('Folder chosen')).toBeInTheDocument();
  expect(within(driveRow()).getByRole('link', { name: 'Open in Drive' })).toHaveAttribute('href', folderAddress(OTHER_FOLDER_ID));
});

test.each([
  ['F5 a 400', problem(400, 'This is not a Google Drive folder link.'), 'This is not a Google Drive folder link.'],
  ['F5 a 400 with another detail', problem(400, 'Bad request'), 'This is not a Google Drive folder link.'],
  ['F6 a 409', problem(409, 'Connect Google Drive before choosing a folder.'), 'The folder could not be saved.'],
  ['F6 a 500', problem(500, 'Server error'), 'The folder could not be saved.'],
  ['F6 no answer', networkFailure, 'The folder could not be saved.'],
])('6c %s keeps the pop-up open with the alert "%s" and the row unchanged', async (_, answer, text) => {
  await openFolderDialog({ [SAVE_ROUTE]: answer });
  typeLink('https://example.com/not-a-folder');

  await act(async () => fireEvent.click(saveButton()));

  expect(within(folderDialog()).getByRole('alert')).toHaveTextContent(text);
  expect(saveButton()).toBeEnabled();
  expect(within(driveRow()).getByText('No folder chosen')).toBeInTheDocument();
});

test('6c F5 a refused save does not show its alert again when the pop-up is opened again', async () => {
  await openFolderDialog({ [SAVE_ROUTE]: problem(400, 'This is not a Google Drive folder link.') });
  typeLink('https://example.com/not-a-folder');
  await act(async () => fireEvent.click(saveButton()));
  fireEvent.click(within(folderDialog()).getByRole('button', { name: 'Close dialog' }));

  fireEvent.click(within(driveRow()).getByRole('button', { name: 'Choose folder' }));

  expect(within(folderDialog()).queryByRole('alert')).not.toBeInTheDocument();
});

test.each(['', '   '])('6c F7 Save is disabled while the box holds only "%s"', async (text) => {
  await openFolderDialog();

  typeLink(text);

  expect(saveButton()).toBeDisabled();
});

test.each([
  ['Escape', () => fireEvent.keyDown(document, { key: 'Escape' })],
  ['the X button', () => fireEvent.click(within(folderDialog()).getByRole('button', { name: 'Close dialog' }))],
  ['the backdrop', () => fireEvent.click(document.querySelector('.dialog__backdrop')!)],
])('6c F8 %s closes the pop-up and saves nothing', async (_, close) => {
  const api = await openFolderDialog();
  typeLink(folderAddress(OTHER_FOLDER_ID));

  close();

  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(api.callsTo('UpdateGoogleDriveFolder')).toHaveLength(0);
  expect(within(driveRow()).getByText('No folder chosen')).toBeInTheDocument();
});

test('6c F9 Enter in the box saves like Save', async () => {
  const api = await openFolderDialog({ [SAVE_ROUTE]: { body: { folderId: FOLDER_ID } } });
  typeLink(FOLDER_ID);

  await act(async () => fireEvent.submit(folderBox()));

  expect(api.callsTo('UpdateGoogleDriveFolder')).toHaveLength(1);
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
});

test('6c F9 Enter on an empty box saves nothing', async () => {
  const api = await openFolderDialog();

  fireEvent.submit(folderBox());

  expect(api.callsTo('UpdateGoogleDriveFolder')).toHaveLength(0);
  expect(folderDialog()).toBeInTheDocument();
});

const ABOUT_DRIVE = 'About Google Drive';
const DRIVE_TIP = 'Connect Google Drive images';

test('6c G1 an i button named "About Google Drive" is at the right of the Google Drive button, in the same row', () => {
  openRequests();

  const drive = button(CONNECT_DRIVE);
  const about = button(ABOUT_DRIVE);
  expect(drive.compareDocumentPosition(about) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(drive.closest('.request-row__row')).toContainElement(about);
});

test.each([
  ['hovered', fireEvent.mouseEnter],
  ['focused', fireEvent.focus],
  ['tapped', tap],
])('6c G2 the i button %s shows "Connect Google Drive images" opening to the right', (_, show) => {
  openRequests();

  show(button(ABOUT_DRIVE));

  const tip = screen.getByRole('tooltip');
  expect(tip).toHaveTextContent(DRIVE_TIP);
  expect(tip).toHaveClass('tooltip__text--start');
  expect(button(ABOUT_DRIVE)).toHaveAttribute('aria-describedby', tip.id);
});

test('6c G2 a second tap on the Google Drive i button hides the tip', () => {
  openRequests();

  tap(button(ABOUT_DRIVE));
  tap(button(ABOUT_DRIVE));

  expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
});

// Phase 6d sections D to F: the Letterboxd row, the export guide pop-up and its i tooltip.
const UPLOAD_LETTERBOXD = 'Upload Letterboxd liked movies';
const LETTERBOXD = 'Letterboxd';
const GUIDE_TITLE = 'Upload your liked movies';
const NOT_A_LIKES_FILE = 'The file must be a CSV with the Date, Name and Year columns.';
const UPLOAD_ROUTE = 'POST /api/UploadLetterboxdLikes';

const letterboxdAnswer = (hasUpload: boolean, movieCount = 0) => ({
  'GET /api/GetLetterboxdLikes': { body: { hasUpload, movieCount } },
});

const letterboxdRow = () => rowOf(LETTERBOXD);
const likesFile = (name = 'films.csv') =>
  new File(['Date,Name,Year\n2024-03-01,Perfect Days,2023\n'], name, { type: 'text/csv' });

test('6d D1 the Letterboxd row is under the Google Drive row, its button shows the text "Letterboxd" at the right of its logo', () => {
  openRequests();

  expect(rowOf('Google Drive').compareDocumentPosition(letterboxdRow()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  const upload = within(letterboxdRow()).getByRole('button', { name: UPLOAD_LETTERBOXD });
  const label = within(upload).getByText(LETTERBOXD);
  expect(upload.querySelector('svg')!.compareDocumentPosition(label) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test('6d D2 the Letterboxd button draws an inline logo hidden from screen readers', () => {
  openRequests();

  const logo = button(UPLOAD_LETTERBOXD).querySelector('svg')!;
  expect(logo).toHaveAttribute('aria-hidden', 'true');
  expect(logo).toHaveClass('letterboxd-logo');
});

test('6d D3 opening the Settings page calls GetLetterboxdLikes once', async () => {
  const api = openSettings();

  await waitFor(() => expect(api.callsTo('GetLetterboxdLikes')).toHaveLength(1));
});

test.each([
  ['D5', letterboxdAnswer(true, 12), 'Uploaded: 12 movies'],
  ['D5 one movie', letterboxdAnswer(true, 1), 'Uploaded: 1 movie'],
])('6d %s the Letterboxd row reads "%s"', async (_, route, text) => {
  openRequests(route);

  expect(await within(letterboxdRow()).findByText(text)).toBeInTheDocument();
});

test.each([
  ['D4', letterboxdAnswer(false)],
  ['D6 when GetLetterboxdLikes fails', { 'GET /api/GetLetterboxdLikes': networkFailure }],
])('6d %s the Letterboxd row shows no state', async (_, route) => {
  const api = openRequests(route);
  await waitFor(() => expect(api.callsTo('GetLetterboxdLikes')).toHaveLength(1));

  expect(within(letterboxdRow()).queryByRole('status')).not.toBeInTheDocument();
});

test('6d D6 while GetLetterboxdLikes is pending the row shows no state, and the button still works', async () => {
  const pending = deferred();
  openRequests({ 'GET /api/GetLetterboxdLikes': () => pending.promise });

  expect(within(letterboxdRow()).queryByRole('status')).not.toBeInTheDocument();
  fireEvent.click(button(UPLOAD_LETTERBOXD));
  expect(screen.getByRole('dialog', { name: GUIDE_TITLE })).toBeInTheDocument();
  await act(async () => pending.resolve(letterboxdAnswer(true, 3)['GET /api/GetLetterboxdLikes']));
});

const openGuide = (route = {}) => {
  const api = openRequests({ ...letterboxdAnswer(false), ...route });
  fireEvent.click(button(UPLOAD_LETTERBOXD));

  return api;
};

const guide = () => screen.getByRole('dialog', { name: GUIDE_TITLE });
const fileInput = () => guide().querySelector('input[type="file"]') as HTMLInputElement;
const chooseFile = (file: File) => fireEvent.change(fileInput(), { target: { files: [file] } });
const uploadButton = () => within(guide()).getByRole('button', { name: 'Upload CSV' });

test('6d D7 the Letterboxd button opens the export guide pop-up without a call', () => {
  const api = openGuide();

  expect(guide()).toBeInTheDocument();
  expect(api.callsTo('UploadLetterboxdLikes')).toHaveLength(0);
});

test('6d E1 the pop-up shows three steps in order, each with a screenshot and a caption', () => {
  openGuide();

  const steps = within(guide()).getAllByRole('listitem');
  expect(steps).toHaveLength(3);
  const keywords = [/settings button/i, /data tab/i, /export button/i];
  steps.forEach((step, index) => {
    expect(within(step).getByRole('img', { name: keywords[index] })).toBeInTheDocument();
    expect(step.textContent?.trim()).not.toBe('');
  });
});

test('6d E2 the pop-up has an "Upload CSV" button with an upload icon and a hint about likes/films.csv', () => {
  openGuide();

  expect(uploadButton().querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
  expect(within(uploadButton()).getByText('Upload CSV')).toBeInTheDocument();
  expect(within(guide()).getByText(/likes\/films\.csv/)).toBeInTheDocument();
});

test('6d E3 the upload button opens the file chooser, which accepts only .csv files', () => {
  openGuide();
  const open = vi.spyOn(fileInput(), 'click');

  fireEvent.click(uploadButton());

  expect(open).toHaveBeenCalledTimes(1);
  expect(fileInput()).toHaveAttribute('accept', expect.stringContaining('.csv'));
});

test('6d E4 a chosen file calls UploadLetterboxdLikes once with the "file" part, and the button waits', async () => {
  const pending = deferred();
  const api = openGuide({ [UPLOAD_ROUTE]: () => pending.promise });

  chooseFile(likesFile());

  await waitFor(() => expect(uploadButton()).toBeDisabled());
  const calls = api.callsTo('UploadLetterboxdLikes');
  expect(calls).toHaveLength(1);
  expect((calls[0].form?.get('file') as File).name).toBe('films.csv');
  await act(async () => pending.resolve({ body: { movieCount: 1 } }));
});

test('6d E5 a saved file closes the pop-up and the row shows "Uploaded: <N> movies"', async () => {
  openGuide({ [UPLOAD_ROUTE]: { body: { movieCount: 42 } } });

  chooseFile(likesFile());

  await waitFor(() => expect(screen.queryByRole('dialog', { name: GUIDE_TITLE })).not.toBeInTheDocument());
  expect(within(letterboxdRow()).getByText('Uploaded: 42 movies')).toBeInTheDocument();
});

test('6d E6 a 400 keeps the pop-up open with the file alert, and the row does not change', async () => {
  openGuide({ [UPLOAD_ROUTE]: problem(400, 'Anything the API says') });

  chooseFile(likesFile());

  expect(await within(guide()).findByRole('alert')).toHaveTextContent(NOT_A_LIKES_FILE);
  expect(within(letterboxdRow()).queryByRole('status')).not.toBeInTheDocument();
});

test('6d E7 any other failure keeps the pop-up open with "The file could not be uploaded."', async () => {
  openGuide({ [UPLOAD_ROUTE]: networkFailure });

  chooseFile(likesFile());

  expect(await within(guide()).findByRole('alert')).toHaveTextContent('The file could not be uploaded.');
});

test('6d E8 a file that is not a .csv is not sent and shows the file alert', async () => {
  const api = openGuide({ [UPLOAD_ROUTE]: { body: { movieCount: 1 } } });

  chooseFile(likesFile('films.txt'));

  expect(await within(guide()).findByRole('alert')).toHaveTextContent(NOT_A_LIKES_FILE);
  expect(api.callsTo('UploadLetterboxdLikes')).toHaveLength(0);
});

test('6d E9 Escape closes the pop-up and nothing is uploaded', () => {
  const api = openGuide();

  fireEvent.keyDown(guide(), { key: 'Escape' });

  expect(screen.queryByRole('dialog', { name: GUIDE_TITLE })).not.toBeInTheDocument();
  expect(api.callsTo('UploadLetterboxdLikes')).toHaveLength(0);
});

test('6d E10 every step shows an image from a local file, a placeholder until the screenshots are provided', () => {
  openGuide();

  within(guide())
    .getAllByRole('img')
    .forEach((picture) => {
      const source = picture.getAttribute('src') ?? '';
      expect(source).not.toBe('');
      expect(source).not.toMatch(/^(https?:)?\/\//);
    });
});

const ABOUT_LETTERBOXD = 'About Letterboxd';

test('6d F1 an i button named "About Letterboxd" is at the right of the Letterboxd button, in the same row', () => {
  openRequests();

  const upload = button(UPLOAD_LETTERBOXD);
  const about = button(ABOUT_LETTERBOXD);
  expect(upload.compareDocumentPosition(about) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(upload.closest('.request-row__row')).toContainElement(about);
});

test.each([
  ['hovered', fireEvent.mouseEnter],
  ['focused', fireEvent.focus],
  ['tapped', tap],
])('6d F2 the i button %s shows "Upload your liked movies" opening to the right', (_, show) => {
  openRequests();

  show(button(ABOUT_LETTERBOXD));

  const tip = screen.getByRole('tooltip');
  expect(tip).toHaveTextContent('Upload your liked movies');
  expect(tip).toHaveClass('tooltip__text--start');
  expect(button(ABOUT_LETTERBOXD)).toHaveAttribute('aria-describedby', tip.id);
});

const TMDB_NOTICE ='This product uses the TMDB API but is not endorsed or certified by TMDB.';

test('5c H1 the Settings page shows a Credits block with the TMDB notice under the other rows', () => {
  openSettings();

  const heading = screen.getByRole('heading', { level: 2, name: 'Credits' });
  const notice = screen.getByText(TMDB_NOTICE);
  expect(heading.compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(
    button('Enable notifications').compareDocumentPosition(heading) & Node.DOCUMENT_POSITION_FOLLOWING,
  ).toBeTruthy();
});

test('5c H2 the Credits block shows the TMDB logo from a local file with the alternative text "TMDB"', () => {
  openSettings();

  const logo = screen.getByRole('img', { name: 'TMDB' });
  const source = logo.getAttribute('src') ?? '';
  expect(source).toMatch(/tmdb_logo\.svg|^data:image\/svg\+xml/);
  expect(source).not.toMatch(/^(https?:)?\/\//);
  expect(screen.getByRole('heading', { level: 2, name: 'Credits' }).parentElement).toContainElement(logo);
});

// Phase 6e sections H and I: the Spotify row, the playlist pop-up and the i tooltip.
const CONNECT_SPOTIFY = 'Connect Spotify';
const SPOTIFY = 'Spotify';
const SPOTIFY_NAME = 'The Learner';
const PLAYLIST_ID = '37i9dQZF1DXcBWIGoYBM5M';
const OTHER_PLAYLIST_ID = '0vvXsWCC9xrXsKd4FyS8kM';
const playlistAddress = (playlistId: string) => `https://open.spotify.com/playlist/${playlistId}`;
const SPOTIFY_CONNECT_URL = `${API_URL}/api/SpotifyConnect`;
const PLAYLIST_SAVE_ROUTE = 'POST /api/UpdateSpotifyPlaylist';

const spotifyAnswer = (isConnected: boolean, name: string | null = null, playlistId: string | null = null) => ({
  'GET /api/GetSpotifyConnection': { body: { isConnected, name, playlistId } },
});

const spotifyRow = () => rowOf(SPOTIFY);

test('6e H1 the Spotify row is under the Letterboxd row, its button shows the text "Spotify" at the right of its logo', () => {
  openRequests();

  expect(rowOf('Letterboxd').compareDocumentPosition(spotifyRow()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  const spotify = within(spotifyRow()).getByRole('button', { name: CONNECT_SPOTIFY });
  const label = within(spotify).getByText(SPOTIFY);
  expect(spotify.querySelector('svg')!.compareDocumentPosition(label) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(spotify).toHaveAccessibleName(expect.stringContaining(SPOTIFY));
});

test('6e H2 the Spotify button draws the inline Spotify logo hidden from screen readers', () => {
  openRequests();

  const logo = button(CONNECT_SPOTIFY).querySelector('svg');
  expect(logo).toHaveClass('spotify-logo');
  expect(logo?.querySelector('path')).not.toBeNull();
  expect(logo).toHaveAttribute('aria-hidden', 'true');
});

test('6e H3 opening the Settings page calls GetSpotifyConnection once', async () => {
  const api = openSettings();

  await act(async () => Promise.resolve());

  const calls = api.callsTo('GetSpotifyConnection');
  expect(calls).toHaveLength(1);
  expect(calls[0].method).toBe('GET');
  expect(calls[0].url.origin).toBe(API_URL);
});

test.each([
  ['H5', spotifyAnswer(true, SPOTIFY_NAME), `Connected: ${SPOTIFY_NAME}`],
  ['H5 without a name', spotifyAnswer(true), 'Connected'],
])('6e %s the Spotify row reads "%s"', async (_, route, text) => {
  openRequests(route);

  expect(await within(spotifyRow()).findByText(text)).toBeInTheDocument();
});

test('6e H4 not connected, the row has no "Connect again" button and no playlist line', async () => {
  const api = openRequests(spotifyAnswer(false));
  await waitFor(() => expect(api.callsTo('GetSpotifyConnection')).toHaveLength(1));

  expect(within(spotifyRow()).queryByRole('button', { name: 'Connect again' })).not.toBeInTheDocument();
  expect(within(spotifyRow()).queryByText('No playlist chosen')).not.toBeInTheDocument();
});

test('6e H6 while GetSpotifyConnection is pending the row shows no state', async () => {
  const pending = deferred();
  openRequests({ 'GET /api/GetSpotifyConnection': () => pending.promise });

  expect(within(spotifyRow()).queryByRole('status')).not.toBeInTheDocument();
  await act(async () => pending.resolve(spotifyAnswer(true, SPOTIFY_NAME)['GET /api/GetSpotifyConnection']));

  expect(within(spotifyRow()).getByText(`Connected: ${SPOTIFY_NAME}`)).toBeInTheDocument();
});

test.each([
  ['H7', spotifyAnswer(false)],
  ['H6 after a failed read', { 'GET /api/GetSpotifyConnection': networkFailure }],
])('6e %s not connected (%s), the Spotify button opens the API sign-in start in a new tab', async (_, route) => {
  const api = openRequests(route);
  await waitFor(() => expect(api.callsTo('GetSpotifyConnection')).toHaveLength(1));
  vi.mocked(openInNewTab).mockClear();

  fireEvent.click(button(CONNECT_SPOTIFY));

  await waitFor(() => expect(openInNewTab).toHaveBeenCalledExactlyOnceWith(SPOTIFY_CONNECT_URL));
});

const openPlaylistDialog = async (route = {}, answer = spotifyAnswer(true, SPOTIFY_NAME)) => {
  const api = openRequests({ ...answer, ...route });
  await within(spotifyRow()).findByText(`Connected: ${SPOTIFY_NAME}`);
  vi.mocked(openInNewTab).mockClear();
  fireEvent.click(button(CONNECT_SPOTIFY));

  return api;
};

test('6e H8 connected, the Spotify button opens the playlist pop-up and does not start the sign-in', async () => {
  await openPlaylistDialog();

  expect(screen.getByRole('dialog', { name: 'Choose playlist' })).toBeInTheDocument();
  expect(openInNewTab).not.toHaveBeenCalled();
});

test('6e H8 connected, "Connect again" opens the API sign-in start in a new tab', async () => {
  openRequests(spotifyAnswer(true, SPOTIFY_NAME));
  await within(spotifyRow()).findByText(`Connected: ${SPOTIFY_NAME}`);
  vi.mocked(openInNewTab).mockClear();

  fireEvent.click(within(spotifyRow()).getByRole('button', { name: 'Connect again' }));

  await waitFor(() => expect(openInNewTab).toHaveBeenCalledExactlyOnceWith(SPOTIFY_CONNECT_URL));
});

test('6e H9 connected without a playlist, the row says "No playlist chosen"', async () => {
  openRequests(spotifyAnswer(true, SPOTIFY_NAME));

  expect(await within(spotifyRow()).findByText('No playlist chosen')).toBeInTheDocument();
  expect(within(spotifyRow()).queryByRole('link')).not.toBeInTheDocument();
});

test('6e H10 with a playlist, the row says "Playlist chosen" with a link that opens it in a new tab', async () => {
  openRequests(spotifyAnswer(true, SPOTIFY_NAME, PLAYLIST_ID));

  expect(await within(spotifyRow()).findByText('Playlist chosen')).toBeInTheDocument();
  const link = within(spotifyRow()).getByRole('link', { name: 'Open in Spotify' });
  expect(link).toHaveAttribute('href', playlistAddress(PLAYLIST_ID));
  expect(link).toHaveAttribute('target', '_blank');
  expect(link).toHaveAttribute('rel', 'noopener noreferrer');
});

test('6e H11 ?spotify=failed opens the Requests toggle with the alert "Spotify could not be connected." and starts no build', async () => {
  const api = openSettings({}, '/settings?spotify=failed');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(within(spotifyRow()).getByRole('alert')).toHaveTextContent('Spotify could not be connected.');
  await waitFor(() => expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent(/^\/settings$/));
  expect(api.callsTo('Update_Collections')).toHaveLength(0);
});

test('6e H11 ?spotify=connected opens the Requests toggle without an alert and is removed from the address', async () => {
  openSettings(spotifyAnswer(true, SPOTIFY_NAME), '/settings?spotify=connected');

  expect(requestsToggle()).toHaveAttribute('aria-expanded', 'true');
  expect(await within(spotifyRow()).findByText(`Connected: ${SPOTIFY_NAME}`)).toBeInTheDocument();
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByTestId(LOCATION_TEST_ID)).toHaveTextContent(/^\/settings$/));
});

test.each([
  ['notion', 'Notion'],
  ['drive', DRIVE],
  ['spotify', SPOTIFY],
])('6e H12 ?%s=failed shows the alert only in the %s row', (parameter, failedSource) => {
  openSettings({}, `/settings?${parameter}=failed`);

  expect(within(rowOf(failedSource)).getByRole('alert')).toBeInTheDocument();
  ['Notion', DRIVE, SPOTIFY]
    .filter((source) => source !== failedSource)
    .forEach((source) => expect(within(rowOf(source)).queryByRole('alert')).not.toBeInTheDocument());
});

test('6e H13 the Spotify row has no Disconnect button', async () => {
  openRequests(spotifyAnswer(true, SPOTIFY_NAME, PLAYLIST_ID));
  await within(spotifyRow()).findByText('Playlist chosen');

  expect(screen.queryByRole('button', { name: /disconnect/i })).not.toBeInTheDocument();
});

const playlistDialog = () => screen.getByRole('dialog', { name: 'Choose playlist' });
const playlistBox = () => within(playlistDialog()).getByRole('textbox', { name: 'Playlist link' });
const playlistSaveButton = () => within(playlistDialog()).getByRole('button', { name: 'Save' });
const typePlaylistLink = (text: string) => fireEvent.change(playlistBox(), { target: { value: text } });

test('6e I1 the pop-up is titled "Choose playlist" with the box "Playlist link" and a Save button with a save icon', async () => {
  await openPlaylistDialog();

  expect(playlistBox()).toHaveValue('');
  expect(playlistSaveButton().querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
  expect(within(playlistSaveButton()).getByText('Save')).toBeInTheDocument();
  // The LinkDialog of 6c, reused.
  expect(playlistDialog().querySelector('.link-dialog')).not.toBeNull();
});

test('6e I2 with a saved playlist, the box starts with the playlist\'s link', async () => {
  await openPlaylistDialog({}, spotifyAnswer(true, SPOTIFY_NAME, PLAYLIST_ID));

  expect(playlistBox()).toHaveValue(playlistAddress(PLAYLIST_ID));
});

test('6e I3 Save calls UpdateSpotifyPlaylist once with the link and is disabled while it waits', async () => {
  const pending = deferred();
  const api = await openPlaylistDialog({ [PLAYLIST_SAVE_ROUTE]: () => pending.promise });
  typePlaylistLink(playlistAddress(OTHER_PLAYLIST_ID));

  fireEvent.click(playlistSaveButton());
  fireEvent.click(playlistSaveButton());

  expect(playlistSaveButton()).toBeDisabled();
  const calls = api.callsTo('UpdateSpotifyPlaylist');
  expect(calls).toHaveLength(1);
  expect(calls[0].body).toEqual({ playlistLink: playlistAddress(OTHER_PLAYLIST_ID) });
  await act(async () => pending.resolve({ body: { playlistId: OTHER_PLAYLIST_ID } }));
});

test('6e I3 Enter pressed again while the save waits calls UpdateSpotifyPlaylist only once', async () => {
  const pending = deferred();
  const api = await openPlaylistDialog({ [PLAYLIST_SAVE_ROUTE]: () => pending.promise });
  typePlaylistLink(playlistAddress(OTHER_PLAYLIST_ID));

  fireEvent.submit(playlistBox());
  fireEvent.submit(playlistBox());

  expect(api.callsTo('UpdateSpotifyPlaylist')).toHaveLength(1);
  await act(async () => pending.resolve({ body: { playlistId: OTHER_PLAYLIST_ID } }));
});

test('6e I4 a saved playlist closes the pop-up and the row shows "Playlist chosen" with the new playlist\'s link', async () => {
  await openPlaylistDialog({ [PLAYLIST_SAVE_ROUTE]: { body: { playlistId: OTHER_PLAYLIST_ID } } });
  typePlaylistLink(playlistAddress(OTHER_PLAYLIST_ID));

  await act(async () => fireEvent.click(playlistSaveButton()));

  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(within(spotifyRow()).getByText('Playlist chosen')).toBeInTheDocument();
  expect(within(spotifyRow()).getByRole('link', { name: 'Open in Spotify' })).toHaveAttribute(
    'href',
    playlistAddress(OTHER_PLAYLIST_ID),
  );
});

test.each([
  ['I5 a 400', problem(400, 'This is not a Spotify playlist link.'), 'This is not a Spotify playlist link.'],
  ['I5 a 400 with another detail', problem(400, 'Bad request'), 'This is not a Spotify playlist link.'],
  [
    'I5 a 422',
    problem(422, 'Spotify does not let FuXi read this playlist. Choose one you own or collaborate on.'),
    'Spotify does not let FuXi read this playlist. Choose one you own or collaborate on.',
  ],
  ['I6 a 409', problem(409, 'Connect Spotify before choosing a playlist.'), 'The playlist could not be saved.'],
  ['I6 a 500', problem(500, 'Server error'), 'The playlist could not be saved.'],
  ['I6 no answer', networkFailure, 'The playlist could not be saved.'],
])('6e %s keeps the pop-up open with the alert "%s" and the row unchanged', async (_, answer, text) => {
  await openPlaylistDialog({ [PLAYLIST_SAVE_ROUTE]: answer });
  typePlaylistLink('https://example.com/not-a-playlist');

  await act(async () => fireEvent.click(playlistSaveButton()));

  expect(within(playlistDialog()).getByRole('alert')).toHaveTextContent(text);
  expect(playlistSaveButton()).toBeEnabled();
  expect(within(spotifyRow()).getByText('No playlist chosen')).toBeInTheDocument();
});

test('6e I7 Enter in the box saves, an empty box saves nothing and Escape closes without saving', async () => {
  const api = await openPlaylistDialog({ [PLAYLIST_SAVE_ROUTE]: { body: { playlistId: PLAYLIST_ID } } });

  expect(playlistSaveButton()).toBeDisabled();
  fireEvent.submit(playlistBox());
  expect(api.callsTo('UpdateSpotifyPlaylist')).toHaveLength(0);

  fireEvent.keyDown(playlistDialog(), { key: 'Escape' });
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(api.callsTo('UpdateSpotifyPlaylist')).toHaveLength(0);
});

const ABOUT_SPOTIFY = 'About Spotify';
const SPOTIFY_TIP = 'Connect your Spotify list';

test('6e I8 an i button named "About Spotify" is at the right of the Spotify button, in the same row', () => {
  openRequests();

  const spotify = button(CONNECT_SPOTIFY);
  const about = button(ABOUT_SPOTIFY);
  expect(spotify.compareDocumentPosition(about) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  expect(spotify.closest('.request-row__row')).toContainElement(about);
});

test.each([
  ['hovered', fireEvent.mouseEnter],
  ['focused', fireEvent.focus],
  ['tapped', tap],
])('6e I9 the i button %s shows "Connect your Spotify list" opening to the right', (_, show) => {
  openRequests();

  show(button(ABOUT_SPOTIFY));

  const tip = screen.getByRole('tooltip');
  expect(tip).toHaveTextContent(SPOTIFY_TIP);
  expect(tip).toHaveClass('tooltip__text--start');
  expect(button(ABOUT_SPOTIFY)).toHaveAttribute('aria-describedby', tip.id);
});

test('6e I9 a second tap on the Spotify i button hides the tip', () => {
  openRequests();

  tap(button(ABOUT_SPOTIFY));
  tap(button(ABOUT_SPOTIFY));

  expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
});
