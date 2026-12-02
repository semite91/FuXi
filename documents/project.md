This file is initializer instructor of my project. 

# CONSTRUCTOR
- This is ai first and ai native project.
- An ai first development environment will help to develop this project.
- Ai-first development will be carried out using Claude Code agent harness.
- Project name will be FuXi.
- Domain terms are defined at /GLOSSARY.md. Use them as written.

# CONTENT
  This project is customized flashcard app. It is designed to enhance english vocabulary. 
  Since Phase 11 many people can use it, each with their own data. A person logs in with Google (see USER MANAGEMENT).
  PostgreSQL will be used for relational database.
  Secrets will be stored in a git-ignored .env file. A .env.example file without values will be committed.
  At second version of this project, secrets will be moved to OpenBao. First version uses only .env file.
  Project's summary described below:

  -- USER MANAGEMENT (Phase 11) --
  - Users: Id, Name, Email (unique), CreatedDate. The first Google login of an email creates the User and its 6 default Config rows.
  - Every row of RotatedWords, Schedule, Settings, Config and PushSubscription has a UserId. The database context filters them by the current User and stamps the UserId on add, so no endpoint can read or change another User's row (another User's id answers 404). Deleting a User deletes its rows.
  - Words keeps only Id, Name and Translation ((Name, Translation) is unique and shared). UserWords holds one User's state of a Word: UserId, WordId, Content, IsKnown, IsReinforcement, ShownCount, KnownCount ((UserId, WordId) is unique). RotatedWords and WordHistory point to a UserWord (UserWordId). The id the API gives for a word is the UserWord's Id.
  - The migration AddUsers deletes nothing: it adds one owner User (OwnerUser) and gives it every old row; each old Word becomes a UserWord with the same Id.
  - Login: GET /api/GoogleLoginStart redirects to Google (scopes openid email profile). GET /api/GoogleLoginCallback swaps the code at Google's token endpoint, reads the ID token (verified email required), finds or creates the User and redirects the pop-up to <FUXI_APP_URL>/login/complete#token=<JWT>. The JWT (HS256, signed with FUXI_JWT_SECRET, which is optional: when empty the API makes a random one once and adds it to the env file (in memory only if there is no env file, so a restart then ends every session); a set one needs at least 32 characters; 30 days, subject = User id, claim picture) is the session: the app keeps it in localStorage and sends it as Authorization: Bearer. There is no refresh; after it expires or after Log out, the person logs in again.
  - Every /api endpoint needs a valid token (401 ProblemDetails otherwise) except GoogleLoginStart, GoogleLoginCallback, GetVapidPublicKey and the Notion, Google Drive and Spotify callbacks. Those callbacks are browser redirects, so the User is kept with the one-time state. NotionConnect, GoogleDriveConnect and SpotifyConnect answer { address } as JSON (the browser cannot send the token on a navigation); the app opens the address.
  - GET /api/GetCurrentUser returns name, email and picture.
  - Notifications: one Quartz trigger repeats at the smallest Notification Period of all Users; each run handles every User that has a Push Subscription alone, with that User's Rotation, Config and Schedule. A User with a longer period is checked more often than asked for.
  - The RAG engine still builds one index. It reads the Settings of the first User (the owner) and fills the content of every User's rotated UserWords.
  - Frontend: /login (logo, Google button, pop-up) and /login/complete are public; every other route needs the session. A logged-in visit to / or /login opens /active. The menu starts with the Google picture and the name, one under the other, and ends with Log out.

  -- REPOSITORY --
  - Project is a monorepo. Top level folders:
    /wwwroot: React PWA
    /backend: .NET API, EF Core, Quartz.NET
    /rag: Python FastAPI engine and RAG files
    /infrastructure/test: test scenarios and test results
  - Docker will not be used. Every part runs directly on local machine. Hosting will be decided later.

  -- PWA --
  - It will be PWA app to trigger push notifications.
  - To create PWA, vite will be used. 
  - Web push API will be used to trigger push notification.
  - App icon is at /fuxi.jpeg location. The page background is the icon's background colour, #FCFAEE. The header shows the FuXi lettering as tall as the menu button.
  - manifest.webmanifest file will be created. It's content will be defined with agent harness.

  -- Push notification --
  - The application will send push notifications at specific intervals.
  - Push notification will open app. Page will show flashcard carousel.
  - Push notification will be fired only inside Notification Windows. Notification Windows will be defined at schedule page.
  

  -- RAG --
  - There will be content related with word at backside of flashcard.
  - Content will be created using RAG.
  - RAG resources will be Spotify, Notion, Google Drive, letterboxd - TMDB
  - Connection infos will be delivered during development
  - < RAG purpose >
  - The Settings page has the "Update embeddings" action, which calls the RAG engine's Update_Collections API.
  - RAG technologies will be defined at next parts.
  - Phase 5 is split: 5a builds the engine core with Notion; Google Drive (5b), letterboxd - TMDB (5c) and Spotify (5d) follow one by one.
  - The engine runs on the Learner's Windows laptop with Python 3.13 and CPU-only PyTorch. It is started from /rag with: uvicorn engine:app --port 8000
  - RAG secrets and settings are RAG_ keys in the root .env, read with python-dotenv: RAG_GEMINI_API_KEY, RAG_TMDB_TOKEN, RAG_GEMINI_MODEL, RAG_TEXT_THRESHOLD, RAG_IMAGE_THRESHOLD, RAG_BATCH_SIZE, RAG_MAX_NOTION_PAGES, RAG_MAX_DRIVE_IMAGES, RAG_EMBEDDING_DEVICE, RAG_EMBEDDING_DTYPE, RAG_MAX_SEQ_LENGTH, RAG_TEXT_MODEL, RAG_REBUILD_COOLDOWN_MINUTES and RAG_LIVE_TESTS.

  -- Words --
  - Words will be added to database manually by the Learner. There is no add word page or api.

  Design, Database, API, push notification and RAG part will be at project.

  # DESIGN
  - It will be developed using React and LESS technologies.
  - React project will use Typescript language.
  - All frontend pages will be implemented from Claude Design using /sync-design skill
  - Claude Design will be single source of truth
  - Design should only contains LESS and React codes. 
  - HTML will be created from components. Components should only contains visual content like visual interaction, visibility preference.
  - Logical functions like content api request will be at services.
  - App's dashboard should open Words page. Words page will be described at next parts.
  - The template is Soft Clay (chosen in Phase 6a): indigo accent, Baloo 2 headings (page titles, flashcard word and translation, dialog titles), Nunito body text, pill buttons, 2 px card borders and double shadows. It is kept only in the LESS token files (color.less, typography.less, border.less, spaces.less); Claude Design was not changed for it. The app shows the light mode; color.less also holds the dark values. The FuXi logo is not changed.
  - The fonts Baloo 2 and Nunito (OFL-1.1) are bundled from the @fontsource npm packages, so no font is loaded from another site.
  - The fonts work offline: the build writes the list of built font files and a cache name for that build into the service worker, which caches them on install (at most 4 seconds, so push is never held back), stores a missed font when it is first loaded, and deletes older font caches on activate. Where the browser supports Static Routing, only font requests reach the worker. The dev server's worker caches no font.
  - Every dialog has a header row with its title and a close (X) button at the top right; only the content under it scrolls. Escape and a click on the backdrop also close it.

    # DESIGN - ROUTES
    - React Router will be used. The header has the FuXi logo and a menu button at the top right. The menu lists Active Words, Words, Schedule, Configs and Settings. There is no bottom tab bar.
    - /words: Words page. It is default page. An unknown path opens it too.
    - /flashcard: Flashcard carousel page. A notification opens it with wordIds.
    - /active: Active Words page. It shows the same Flashcard carousel, filled with the Due Words.
    - /schedule: Schedule page.
    - /config: Config page. Its title is "Configs".
    - /settings: Settings page.
  
    # DESIGN - API CONNECTION
    API - frontend connections described below. 
    There will be apis with same name as described below. 
    APIs' content will be defined at API part.
    Frontend calls both .NET API and Python FastAPI directly. CORS will be enabled at both APIs.

    -- flashcard --
    - Flashcard page's word data source depends on where user comes from:
      If user comes from notification, word ids will be taken from notification payload's wordIds value and GetCardWords api will be called.
      If user comes from Active Words page, data will be taken by GetWordsByActive api.
    - When user clicks to Yes or No buttons at flashcard component's front side, UpdateWordKnownStatus api will be called and card turns to back side.
    If button text is Yes, isKnown value should be true, if it is no, value should be false.
    - When user opens Word History toggle clicking text and arrow icon at flashcard component's back side, if history is not exists, it should loaded by GetWordHistory api call.
    - When user clicks to reinforcement button next at the top right side of flashcard component's back side, next word should be shown and UpdateIsReinforcement api should be called with true parameter value.
    - After getting card data, GetWordContent api is called with words whose Content value is empty, one Word per request, 2 requests in flight at once (the engine makes the Words of one request one after another); each Word's content is shown and stored when it arrives. Its body is { "words": [{ "name", "translation" }] }; the Translation is the word's meaning. Last, GetWordContent data and card data should be merged by word. Every generated content will be passed to UpdateWordContent api with word id.
    - Back side of card shows a loading state until content arrives. Word Content is a JSON string and is shown by its method: text methods (story, quote, film reference) show title and content as plain text, with the source reference as a small caption; photo shows the image (an https or data:image/jpeg link); music shows song title, artist, the lyric excerpt (when there is one) and a link to the song. Only https image and song links, and data:image/jpeg images, are shown. An old plain-text Content is shown as a story. If it cannot be generated, the card says that content is not available.
    - When the app opens, the frontend calls the RAG engine's Init_RAG once. A failure is not shown.
    - The X button at the top right of the back side is the reinforcement button.
    - The back side has no dots and no Done button. The two card edges are the arrows: each shows an arrow over a faint tint only while the pointer or the keyboard focus is on it, and a swipe of 60 pixels or more moves to the next or previous word. On the last card's back side the right edge opens the Done screen.
    - The History toggle sits directly under the Content, not at the bottom of the card. It opens like a parchment unrolling, with a rolled edge that travels down with the sheet; the menu opens the same way.
    - The music Content is one line, a note, the song title and the artist, and an arrow out; the whole line is the link to the song, and there is no "Listen" text. An edition suffix of the title (for example " - Remastered 2009") is left out of the line.
    - Design (Phase 6b, chosen by the Learner): every page is a parchment sheet with a torn edge over an ink-wash landscape (mountains and bamboo); the logo keeps its own background because the landscape starts below the header. The accent color is terracotta #b8623f. The menu button has no frame. The Words filter panel, the menu and the History use the same parchment gradient.
    - While user is moving between carousels, user can move forward freely. User can move back, but they can see just back side of card. 
      If user comes last card, its right edge shows the Done screen.

    -- active words --
    - When user opens Active Words page Frontend should be called GetWordsByActive api. Content flow is same as flashcard's GetWordContent flow.
    - If there is no word to display, "Keep working like this; there are no words to review at the moment." text will be visible.
    
    -- config --
    - When user opens Config page, data should be loaded by GetConfigs api call.
    - When user clicks to Config page's save button (It means saves config), if row's Code value is NotificationPeriod, UpdateNotificationPeriod api should be called.
    If it is not, UpdateConfig should be called.

    -- settings --
    - When user clicks "Update embeddings" and confirms with Yes, Update_Collections api of the RAG engine is called. The result is shown in a dialog. When it succeeds, ClearWordContent api is called: the stored Content came from the old embeddings, so it is emptied and each card makes it again when it is shown (GetWordContent flow).
    - Settings page has "Enable notifications" button under the "Update embeddings" row. Browser asks notification permission only after this button is clicked. Permission state is visible at Settings page.
    - The "Update embeddings" confirm pop-up shows a big amber i icon above its title and the text "Your info will be synced". The result dialog does not.
    - Settings page has a "Requests" toggle after the "Enable notifications" row and before the Credits block. It is closed every time the page opens.
    - Every source button in the Requests toggle shows its logo with the source's name as text at its right (for example the Notion logo, then "Notion"); sources added in later phases follow the same pattern.
    - The Requests toggle holds the Notion row: a Notion logo button with the text "Notion", named "Connect Notion", and the state "Not connected", "Connected: <workspace>" or "Connected", read with GetNotionConnection when the page opens. The button goes to the API's NotionConnect, also when Notion is connected (to reconnect, for example to share more pages). There is no Disconnect button yet.
    - An "About Notion" i button at the right of the Notion button shows the tooltip "Connect Notion pages" on hover, keyboard focus and tap; a second tap, Escape, the pointer leaving or the focus leaving hides it. Only i buttons open their tip on a tap; other tooltips (such as the reinforcement button's) show on hover and focus.
    - After the sign-in the API sends the browser back to /settings?notion=connected or ?notion=failed. The page then opens the Requests toggle, shows "Notion could not be connected." as an alert on a failure, starts no build, and removes the value from the address without a reload.
    - Each source is one request row (components/request_row), a group named after the source: the logo button with its name, the i button, the state and the sign-in alert, and the source's own lines under them.
    - Under the Notion row is the Google Drive row: a Google Drive logo button with the text "Google Drive", named "Connect Google Drive", and the state "Not connected", "Connected: <email>" or "Connected", read with GetGoogleDriveConnection when the page opens. The button goes to the API's GoogleDriveConnect, also to reconnect. An "About Google Drive" i button shows the tooltip "Connect Google Drive images" like the Notion one. There is no Disconnect button yet.
    - When Google Drive is connected, the row also says "No folder chosen", or "Folder chosen" with an "Open in Drive" link that opens the folder in a new tab, and has a "Choose folder" button. It opens the "Choose folder" pop-up (components/link_dialog, which Spotify's playlist link will reuse): a "Folder link" box, started with the saved folder's link, and a Save button with a save icon. Save (or Enter) calls UpdateGoogleDriveFolder; it is disabled while the box is empty or the save waits. A saved folder closes the pop-up and updates the row; a 400 shows "This is not a Google Drive folder link.", any other failure "The folder could not be saved.", both as an alert in the pop-up. Escape, the X or the backdrop closes it without saving.
    - ?drive=connected or ?drive=failed works like ?notion: the toggle opens, a failure shows "Google Drive could not be connected." in the Google Drive row, and the value is removed from the address.

    - Under the Google Drive row is the Letterboxd row: a Letterboxd logo button with the text "Letterboxd", named "Upload Letterboxd liked movies", and the state "No file uploaded" or "Uploaded: <N> movies" ("1 movie" for one), read with GetLetterboxdLikes when the page opens. An "About Letterboxd" i button shows the tooltip "Upload your liked movies".
    - The Letterboxd button opens the "Upload your liked movies" pop-up (components/upload_guide_dialog): three numbered steps of Letterboxd's data export (the Settings button, the Data tab, the export button), each with a screenshot (image/letterboxd_export_step_*.svg, placeholders until the Learner provides the screenshots) and a caption, a hint to upload likes/films.csv, and an "Upload CSV" button with an upload icon that opens the file chooser (.csv only). The chosen file is sent with UploadLetterboxdLikes; the button is disabled while it waits. A saved file closes the pop-up and updates the row; a file that is not a .csv or a 400 shows "The file must be a CSV with the Date, Name and Year columns.", any other failure "The file could not be uploaded.", both as an alert in the pop-up. Escape, the X or the backdrop closes it without uploading.

    - Under the Letterboxd row is the Spotify row: a Spotify logo button with the text "Spotify", named "Connect Spotify", and the state "Not connected", "Connected: <name>" or "Connected", read with GetSpotifyConnection when the page opens. An "About Spotify" i button shows the tooltip "Connect your Spotify list". Not connected, the button goes to the API's SpotifyConnect (the Spotify sign-in); connected, it opens the playlist pop-up. There is no Disconnect button yet.
    - When Spotify is connected, the row also says "No playlist chosen", or "Playlist chosen" with an "Open in Spotify" link that opens the playlist in a new tab, and has a "Connect again" button that goes to SpotifyConnect. The playlist pop-up is the same components/link_dialog as the Google Drive one, titled "Choose playlist", with a "Playlist link" box and a Save button with a save icon. Save calls UpdateSpotifyPlaylist; a saved playlist closes the pop-up and updates the row; a 400 shows "This is not a Spotify playlist link.", a 422 shows "Spotify does not let FuXi read this playlist. Choose one you own or collaborate on.", any other failure "The playlist could not be saved.", both as an alert in the pop-up.
    - ?spotify=connected or ?spotify=failed works like ?notion and ?drive: a failure shows "Spotify could not be connected." in the Spotify row.

    -- schedule --
    - When user opens schedule page, data should be loaded by GetSchedule api with current month's start and end date-times.
    - When user selects new Notification Window from schedule, UpdateSchedule api will be called. If user changes an existing Notification Window, its id will be sent too.
    - When user changes visible month GetSchedule api should be called with new month's parameters.
    - The calendar has Month, Week and Day views. GetSchedule is called again only when the view shows dates outside the loaded range.
    - When user edits an existing Notification Window, the dialog has a Delete button that calls DeleteSchedule api.
    - Date-times are sent to backend as UTC.

    -- words --
    - Words page will gets empty at first.
    - When user applies the filter fields, GetWordsByFilter api will be called.
    - When user clicks a word name, its Word History is loaded by GetWordHistory api and shown in a dialog.
    - Columns can be sorted in the browser without a new api call.
    - If there is data, no pagination will be implemented.

  # Database
  This part includes relational database's tables and it's columns.
  InputType value describe below should be enum. Enum options will be CheckboxList, Radiobutton, String, Number, Date.
  Entity Framework will be used to connect PostgreSQL with .NET. Code-first approach will be implemented. So, tables described below.
  Config table's defaults values also described below.  
  All date-time columns are timestamptz and stored as UTC.
  All period values are minutes.


  -- Words --
  Id: Guid, primary_key
  Name: text
  Translation: text
  Content: text
  IsKnown: bool
  IsReinforcement: bool
  ShownCount: number
  KnownCount: number

  -- RotatedWords --
  Id: Guid, primary_key
  WordId: Guid, foreign_key
  LastShownDate: timestamptz, nullable. Null means word is due now.
  Counter: number. New entry starts with 1.

  -- Config --
  Id: Guid, primary_key
  Name: text
  Code: text
  Value: text. It is parsed according to InputType.
  InputType: enum

    Default values of Config table (Name, Code, Value, InputType):
    Rotation Count, RotationCount, 20, number
    Rotation period, RotationPeriod, 15, number
    Reinforcement period, ReinforcementPeriod, 10800, number
    Notification period, NotificationPeriod, 15, number

  -- WordHistory --
  Id: Guid, primary_key
  WordId: Guid, foreign_key
  IsKnown: bool
  Date: timestamptz

  -- Schedule --
  Id: Guid, primary_key
  StartDate: timestamptz
  EndDate: timestamptz

  -- PushSubscription --
  Id: Guid, primary_key
  Endpoint: text
  P256dh: text
  Auth: text
  CreatedDate: timestamptz

  -- Settings --
  One set of values for the whole app (no UserId column yet). It is created empty. There is no general Settings API; the Notion, Google Drive and Spotify sign-ins, the Google Drive folder and Spotify playlist saves and the Letterboxd upload write their rows.
  Codes: NotionAccessToken, NotionRefreshToken (stored, not used yet), NotionWorkspaceName, GoogleDriveRefreshToken, GoogleDriveEmail, GoogleDriveFolderId, SpotifyRefreshToken, SpotifyUserId, SpotifyName, SpotifyPlaylistId and LetterboxdLikedFilmsCsv (the text of the uploaded liked movies file). The RAG engine reads NotionAccessToken, GoogleDriveRefreshToken, GoogleDriveFolderId, SpotifyRefreshToken, SpotifyPlaylistId and LetterboxdLikedFilmsCsv read-only; its only write is a rotated SpotifyRefreshToken (see Spotify).
  Id: Guid, primary_key
  Code: text, unique
  Value: text


  # API
  APIs that will be used at this project described below.
  APIs' triggering place and time describe at DESIGN - API CONNECTION section.

  - GetNotificationWords
    It will gets full date as parameter. Filters data from RotatedWords table.
    If the number of records in the `RotatedWords` table is less than the value specified in the `Value` column of the record in the `Config` table where `Code` is 'RotationCount', then a number of records equal to the difference is added to the `RotatedWords` table. These records are selected randomly from those in the `Words` table for which the `IsKnown` value is `false` or the `IsReinforcement` value is `true`, and which are not already in `RotatedWords`.
    Second, RotatedWords table should be filtered according to below rule. This filtered list are sent formatting as output model. Rule:
    If word's IsReinforcement value is false below formula should be used:
      LastShownDate is null or ((RotatedWords.Counter * RotationPeriod) + RotatedWords.LastShownDate) <= Now
    If this value is true
      LastShownDate is null or (ReinforcementPeriod + RotatedWords.LastShownDate) <= Now
    Output model will be list of Words.Id and Words.Name.
  - GetCardWords
    It gets word ids joined with comma. It splits from comma. This word array are filtered at both RotatedWords and Words tables and merges. Output model should be:
    Words.Id, Words.Name, Words.Translation, RotatedWords.Counter, Words.IsReinforcement, RotatedWords.LastShownDate, Words.Content
  - UpdateWordContent
    It takes id as Guid and content as text. It updates Content column of Words entry that filtered by Id using id value.
  - UpdateWordKnownStatus
    It will gets word id as guid and isKnown as boolean. All steps below run in one transaction.
    RotatedWords entry is filtered by word id. If isKnown is true entry's Counter value will be increased one, it is not Counter will be 1. LastShownDate will be updated to now.
    Words entry is filtered by word id. ShownCount will be increased one. If isKnown is true, KnownCount will be increased one and IsKnown will be true.
    A new WordHistory entry is added with word id, isKnown and now.
    Known words stay at RotatedWords table.
  - GetWordHistory
    It takes word id as Guid. It returns WordHistory entries of the word, newest first. Output model: IsKnown, Date.
  - GetWordsByFilter
    There should be FilterRequest model. It will be consist of Name as text, IsReinforcement and IsKnown as boolean. These 3 fields should be used to filter from Words table. Last field is IsRotated and it will be boolean. It will filter from RotatedWords table. 
    Empty filter field means any value.
    Words table and RotatedWords table will be joined using left join.
    IsRotated field will be added to filtered data. This value will be true if this word is exist at RotatedWords table.
    Output model should be Words.Id, Words.Name, Words.IsReinforcement, Words.IsKnown, RotatedWords.LastShownDate, Words.ShownCount, Words.KnownCount, IsRotated, RotatedWords.Counter. Counter is null when the word is not in RotatedWords.
  - GetWordsByActive
    First, it will find word ids with GetNotificationWords function with current date. Second, GetCardWords function should be called using word ids as parameter. Last data should be returned as response. Output model should be same as GetCardWords.
  - GetConfigs
    It gets Config table data. Output model will be ConfigId, Code, Name, Value and InputType
  - GetSchedule
    It gets period as parameter. Period will be date-time array, consist of 2 value.
    Schedule table's data will be filtered by overlap: entries whose StartDate is smaller than second value of period and EndDate is bigger than first value of period.
    Output model: Id, StartDate, EndDate.
  - UpdateSchedule
    It takes optional id, start date-time and end date-time.
    If new Notification Window overlaps another entry, request is rejected.
    If id is not empty, entry with this id is updated. If it is empty, a new entry is added.
  - DeleteSchedule
    It takes id as Guid. It deletes Schedule entry with this id.
  - UpdateIsReinforcement
    It takes isReinforcement boolean value and wordId as Guid. It updates IsReinforcement value of Words entry that filtered by Id using wordId value.
    After updating Words table, the related word's entry is deleted from RotatedWords table.
  - UpdateConfig
    It takes id as Guid and value as text. It updates Value column of Configs entry that filtered by Id using id value.
  - UpdateNotificationPeriod
    First, UpdateConfig function will be ran with id and value parameters. 
    Quartz.NET's timed task is stopped. Started with new interval. New interval should be value parameter in minutes.
  - GetVapidPublicKey
    It returns VAPID public key.
  - NotionConnect
    It redirects the browser to Notion's sign-in page with the client ID, the redirect URI and a one-time state that lasts 10 minutes. Without the Notion keys it redirects to <FUXI_APP_URL>/settings?notion=failed.
  - NotionCallback
    Notion sends the browser here with code and state. A known, unused state lets the API swap the code for the tokens (with the client secret, never sent to the browser or logged) and save them in the Settings table. It redirects to <FUXI_APP_URL>/settings?notion=connected, or ?notion=failed on any error.
  - GetNotionConnection
    It returns isConnected and workspaceName. The token is never returned.
  - GoogleDriveConnect
    It redirects the browser to Google's sign-in page (https://accounts.google.com/o/oauth2/v2/auth) with the client ID, the redirect URI, scope drive.readonly, access_type=offline, prompt=consent and a one-time state that lasts 10 minutes. A state belongs to one source: a Notion state is refused here and the other way round. Without the Google keys it redirects to <FUXI_APP_URL>/settings?drive=failed.
  - GoogleDriveCallback
    Google sends the browser here with code and state. A known, unused state lets the API swap the code for the tokens at https://oauth2.googleapis.com/token (with the client secret, never sent to the browser or logged). The answer must hold an access token, a refresh token and the drive.readonly scope. The access token is used once for Drive's about call (the account's email) and is not saved. GoogleDriveRefreshToken and GoogleDriveEmail are saved in one transaction; a different email than the saved one also empties GoogleDriveFolderId. It redirects to <FUXI_APP_URL>/settings?drive=connected, or ?drive=failed on any error.
  - GetGoogleDriveConnection
    It returns isConnected, email and folderId. The refresh token is never returned.
  - UpdateGoogleDriveFolder
    It takes folderLink: a https://drive.google.com/drive/folders/<id> link (also with /u/<n>/, a closing slash or a query) or a bare folder ID. Only the form is checked; Google is not called. It saves GoogleDriveFolderId and returns folderId. Anything else answers 400 "This is not a Google Drive folder link."; without a connected Google Drive it answers 409.
  - SpotifyConnect
    It redirects the browser to Spotify's sign-in page (https://accounts.spotify.com/authorize) with the client ID, the redirect URI, the scopes playlist-read-private and playlist-read-collaborative, show_dialog=true (so "Connect again" can pick another account) and a one-time state that lasts 10 minutes (a state belongs to one source). Without the Spotify keys it redirects to <FUXI_APP_URL>/settings?spotify=failed. Spotify allows an http redirect address only for a loopback address written as 127.0.0.1.
  - SpotifyCallback
    Spotify sends the browser here with code and state. A known, unused state lets the API swap the code for the tokens at https://accounts.spotify.com/api/token (with the client ID and secret in a Basic header, never sent to the browser or logged). The answer must hold an access token, a refresh token and both playlist scopes. The access token is used once for GET /v1/me (the user id and display name) and is not saved. SpotifyRefreshToken, SpotifyUserId and SpotifyName (the user id when there is no display name) are saved in one transaction; a different user id than the saved one also empties SpotifyPlaylistId. It redirects to <FUXI_APP_URL>/settings?spotify=connected, or ?spotify=failed on any error.
  - GetSpotifyConnection
    It returns isConnected, name and playlistId. The refresh token and the user id are never returned.
  - UpdateSpotifyPlaylist
    It takes playlistLink: a https://open.spotify.com/playlist/<id> link (http too; also with /intl-xx/, the older /user/<name>/ or a query), a spotify:playlist:<id> or older spotify:user:<name>:playlist:<id> address or a bare 22 character playlist ID. It gets an access token from the saved refresh token and calls the playlist's items once; only then it saves SpotifyPlaylistId and returns playlistId. A playlist the account cannot read (Spotify 401, 403, 404) answers 422 "Spotify does not let FuXi read this playlist. Choose one you own or collaborate on."; a refused refresh token (400, 401) answers 409 "Connect Spotify again"; other Spotify failures answer 502; empty Spotify .env keys answer 409. Anything else (an album, track or artist link, another site) answers 400 "This is not a Spotify playlist link."; without a connected Spotify it answers 409.
  - GetLetterboxdLikes
    It returns hasUpload and movieCount (the movie rows of the saved file). The file's text is never returned.
  - UploadLetterboxdLikes
    It takes one file in the "file" part of a multipart form: the liked movies file of Letterboxd's export (likes/films.csv). The file must be UTF-8 text (a BOM is allowed), at most 5 MB, without a NUL character, with the Date, Name and Year columns and at least one movie row (a name and a numeric year, as the engine reads it). The request must carry the header X-Requested-With: FuXi, which the app sends; without it the answer is 400, so a form on another website cannot overwrite the file. Its text is saved in LetterboxdLikedFilmsCsv, replacing the old text, and movieCount is returned. Anything else answers 400 "The file must be a CSV with the Date, Name and Year columns." and changes nothing.
  - SavePushSubscription
    It takes Endpoint, P256dh and Auth. It adds a PushSubscription entry. If endpoint already exists, it is not added again.


  # PUSH NOTIFICATION
  - App will triggers push notification at specific time intervals.
  - This interval will be at Config table. The Value column of the record with a Code value of "NotificationPeriod".
  - When task runs, if date and time is not inside any Notification Window, push notification won't sent. Notification Windows are Schedule table's entries. The time between the StartDate and EndDate in each record is a Notification Window.
  - If GetNotificationWords returns no word, push notification won't sent.
  - If Learner ignores a notification, same words will be sent again at next run.
  - Notification payload: JSON with title and wordIds. Title is word names joined with ", ", wordIds is word ids joined with comma.
  - GetNotificationWords returns Due Words in this order: never shown first, then the oldest LastShownDate, then by Name.
  - Payload is at most 3993 bytes, the aes128gcm limit of push services. It is UTF-8 JSON without \uXXXX escapes. Words that do not fit come in a later run, after the Learner answers the sent ones. A Word too long for one push is skipped with a warning.
  - Notifications use one tag, so a newer notification replaces the older one.
  - Notification click opens /flashcard with wordIds. If FuXi is already open in a tab, that tab is focused and moved to /flashcard; otherwise a new window opens.
  - Quartz.NET uses RAM store. Trigger is created from Config at startup. The first run comes one Notification Period after startup or after UpdateNotificationPeriod. If the Notification Period cannot be read at startup, the error is logged and the API starts without the timed task.
  - A Notification Window contains now when StartDate <= now < EndDate.
  - The timed task does not change Words or RotatedWords.
  - Workflow and order listed below
    Register service worker at main entry script right after page loads
    Learner clicks "Enable notifications" button at Settings page. Ask permission to user for notification
    The setup script runs the backend's generate-vapid-keys command, which creates the VAPID keys with .NET's built-in cryptography. It is done once. Keys and VAPID_SUBJECT (a mailto: or https: contact) are stored at .env file.
    Page will call subscribe() with VAPID public key which will get with GetVapidPublicKey api call, and get back a subscription object.
    Page will send the subscription to backend with SavePushSubscription api, which stores it in a database.
    Quartz.NET will triggers task
    Backend will sign the message with VAPID key using the Lib.Net.Http.WebPush library. Payload is encrypted with aes128gcm, so every browser, Safari included, accepts it.
    Post signed message using PushServiceClient.RequestPushMessageDeliveryAsync function to every subscription's endpoint. If endpoint returns 410 Gone or 404 Not Found, subscription is deleted. Other failures are logged and the subscription is kept. Subscriptions are sent in parallel, and each send signs with its own VAPID authentication.
    The service worker will wake up and show the notification.
  

  # RAG
  - RAG architecture, models and tools to be used defined below
  - RAG resources will be Spotify, letterboxd, TMDB, Google Drive and Notion

  - There will be python files: resource, base, embedding_pipeline, rag_client, llm_client, engine, evaluation. Every file described separately below
    
    # resource
    - Resources will be developed SOLID principles' open closed principle.
    - Ask me about any gaps or requirements in the processes of connecting to sources and retrieving data, and we will proceed step by step.

      # NOTION
      - Notion API will be used
      - The token comes from the Settings table (NotionAccessToken), saved by the sign-in on the Settings page. It is read with a read-only connection from the FUXI_DB_* keys at each build, so a new sign-in needs no restart. RAG_NOTION_TOKEN is no longer used.
      - Without a token Notion is skipped and the build can still be complete. A 401 answer fails the source with "connect Notion again on the Settings page", so the old collections are kept.
      - All data will be taken
      - A parent page that is not shared with the integration (403 or 404) ends the page's path; the page is still read. Other Notion errors make the source fail.
      - A dropped connection or a timeout is tried again after 1, 2, 4 and 8 seconds (at most 5 attempts), like the 429 answer.
      - Each read writes its summary to the embedding log: pages, calls, rate limit waits, network retries and seconds.

      # Google Drive
      - Google Drive API will be used
      - Just images will be taken. Image name, content, date and path
      - Image's itself will be embedded.
      - From Phase 6c the Learner connects their own Google account on the Settings page (scope drive.readonly) and chooses one folder. At each build the engine reads GoogleDriveRefreshToken and GoogleDriveFolderId from the Settings table (read-only) and gets an access token from https://oauth2.googleapis.com/token with GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET from the root .env. The access token stays in memory and is asked again shortly before its hour ends. httpx calls the token endpoint and the Drive REST API; the service account and RAG_GOOGLE_SERVICE_ACCOUNT_FILE are gone.
      - Not connected, or connected without a folder: Google Drive is skipped ("resource google_drive: not connected, skipped" or "no folder chosen, skipped") and the build is still complete. A missing GOOGLE_CLIENT_ID or GOOGLE_CLIENT_SECRET, or an unreadable Settings table, fails Google Drive.
      - The Google app stays in Testing status, so Google ends its refresh tokens after 7 days. invalid_grant from the token endpoint, or a 401 from Drive, fails Google Drive with "Google Drive token rejected: connect Google Drive again on the Settings page"; the old collections are kept.
      - Only the chosen folder and its subfolders are read, breadth first: each folder's images and subfolders that are not in the trash. A folder in two places is read once. A chosen ID that is not a Drive ID, a folder the account cannot see (403 or 404), a file or a trashed folder fails Google Drive with "Google Drive folder not found: choose the folder again on the Settings page".
      - Each image is downloaded as Drive's 512 px thumbnail; the full file is used only when there is no thumbnail. It becomes a JPEG of at most 512 px. A file Pillow cannot open is skipped and counted in the embedding log.
      - The date is the photo's taken time when Drive has it, otherwise its created time. The path starts at the chosen folder's name and goes down to the image's own folder; the folders above the chosen one are not part of it.
      - Errors and retries follow Notion and use the same shared retry code: a 429 (or Drive's 403 rateLimitExceeded / userRateLimitExceeded), a 5xx, a dropped connection or a timeout is tried again after 1, 2, 4 and 8 seconds (at most 5 attempts). The token request uses the same rules. Each read writes its summary to the embedding log; its calls include the token request.
      - Images are downloaded and prepared in parallel by a few workers. CLIP decodes each batch from Base64, so memory stays bounded.

      # letterboxd, TMDB
      - The liked movies are taken from letterboxd's own data export (likes/films.csv), not its API (the API is a closed beta). From Phase 6d the Learner uploads the file on the Settings page; the API keeps its text in the Settings table (LetterboxdLikedFilmsCsv) and the engine reads it from there at each build (read-only), so a new upload needs no restart. There is no RSS feed and no scraping.
      - No uploaded file skips the source ("resource letterboxd_tmdb: no liked movies uploaded, skipped") and the build is still complete. An unreadable Settings table fails it.
      - Each row is searched in TMDB's search movie api by name and year (language en-US). The search asks for the row's year as the primary release year. Among the results of that year, one whose title or original title equals the row's name is taken first, otherwise the first result of that year; a movie without such a result is skipped and counted in the embedding log.
      - The liked movies' name, director, musician (original music composer), scriptwriter, genre, summary and the top 10 billed actors are taken from TMDB's movie details api with credits.
      - TMDB is called with its API Read Access Token (RAG_TMDB_TOKEN) as a Bearer header. Calls follow the shared retry rules; movies are looked up in parallel by a few workers.
      - A file without the Name or Year column, or an empty RAG_TMDB_TOKEN, makes the source fail, so the build is not complete and the old collections are kept.
      - The liked Date of the file is the document's timestamp.
      - The Settings page shows a Credits block with the TMDB logo and "This product uses the TMDB API but is not endorsed or certified by TMDB."

      # Spotify
      - From Phase 6e the Learner connects their own Spotify account on the Settings page (scopes playlist-read-private and playlist-read-collaborative) and chooses one playlist of their own. The first design (Phase 5d: liked songs, a helper script and a token file) was replaced because since February 2026 Spotify returns a playlist's items only to a user who owns or collaborates on it, so a token made from the client ID and secret alone cannot read them.
      - At each build the engine reads SpotifyRefreshToken and SpotifyPlaylistId from the Settings table (read-only) and gets an access token from https://accounts.spotify.com/api/token with SPOTIFY_CLIENT_ID and SPOTIFY_CLIENT_SECRET from the root .env (Basic header). The access token stays in memory; a different refresh token in the answer replaces the saved SpotifyRefreshToken (the one write the engine makes, an UPDATE of the existing row; a failed save does not fail the read). The playlist's songs are read 50 per page from GET /v1/playlists/{id}/items by following Spotify's next link, which must stay on the playlist's items address and move forward. The song is read from the entry's item (the older name track is also read).
      - Not connected, or connected without a playlist: Spotify is skipped ("resource spotify: not connected, skipped" or "no playlist chosen, skipped") and the build is still complete. A missing SPOTIFY_CLIENT_ID or SPOTIFY_CLIENT_SECRET, or an unreadable Settings table, fails Spotify.
      - invalid_grant from the token endpoint, or a 401, fails Spotify with "Spotify token rejected: connect Spotify again on the Settings page"; invalid_client says to check the client keys; a 403 or 404 on the playlist fails it with "Spotify playlist not found: choose the playlist again on the Settings page". The old collections are kept. A refresh call that fails is not tried again (Spotify may have used the token), except after a 429; the playlist calls follow the shared retry rules (a 429, a 5xx, a dropped connection or a timeout is tried again after 1, 2, 4 and 8 seconds, at most 5 attempts).
      - One text document per song, no splitter: "Song:", "Musician:" (artist names joined with ", "), "Album:" and "Link:" (an open.spotify.com link) lines; a line without a value is left out. An entry without a song, an episode, a local file or a song without a name is skipped and counted; the same track once. The timestamp is the time the song was added to the playlist, and the path is empty.

    # embedding_pipeline
    - It will be convert resources' data to embed
    - There will be model argument of this file. These are create and update embedding processes
    - When user opens app, the frontend calls Init_RAG. If there is not embedding data, it starts one background build; if there is, it answers at once.
    - If user wants to update embedding, engine runs and it triggers update embedding pipeline from this file.
    - ChromaDB will be used for vector embedding database
    - ChromaDB will use HNSW indexing with cosine distance. Collections are fuxi_text and fuxi_image, stored in rag/chroma_data.
    - ChromaDB is used embedded (PersistentClient) with embeddings computed by FuXi and anonymized telemetry off. No ChromaDB server is run, because ChromaDB 1.5.9 has open CVEs in its HTTP server.
    - One create or update reads at most RAG_MAX_NOTION_PAGES (125) new or edited Notion pages and embeds at most RAG_MAX_DRIVE_IMAGES (250) new Google Drive images; the rest wait for the next update, so a first fill takes several updates. An update keeps what is already stored: an unchanged Notion page is reused, and a page that was edited but is over the limit keeps its old documents. A stored Drive image (found by its folder path and file name) is reused, not downloaded or embedded again, so an image that was edited in Drive keeps its old vector until it is renamed or the collection is created again.
    - Documents are embedded in batches of RAG_BATCH_SIZE (8). The text model runs in float32 (RAG_EMBEDDING_DTYPE) on the GPU only when PyTorch can run a kernel on it, else on the CPU (RAG_EMBEDDING_DEVICE), and reads at most RAG_MAX_SEQ_LENGTH (512) tokens; Notion pages are cut into chunks of that many tokens (no overlap; a page with under 10 characters is not embedded). RAG_TEXT_MODEL chooses the text model (intfloat/multilingual-e5-small by default, 384 numbers; Qwen3-Embedding-0.6B gave 1024 and was about 10 times slower on the CPU); the collection records which model made its vectors, and a build or update with another model embeds every text again. A vector is looked up by the hash of its text in the live collection and in a progress collection (fuxi_progress) that a build writes as it goes: a rebuild, a repeated text and a build that stopped partway embed nothing twice; the progress collection is deleted after a successful swap. Texts are embedded longest first, so a batch pads little.
    - All steps will be logged manually to text file. It will be under /logs/embedding path with yyyy_MM_dd_HH_mm date formatted file name.
    - If data is image. Image's embeds will be stored second collection.
    - Plain data will be used as one of the parameter while adding to collection. If data is image, image will be converted to Base64 and it will be used as collection's data.
    - Before CLIP embeds an image document, its Base64 is decoded back into a picture.
    - Every resource types will be own model and function but pipeline - workflow will be same.
    - Workflow described as below:
      + If mode is create:
        - Data will be looped according to batch_size.
        - Id will be generated as guid. It will be unique.
        - New model will be created using id, data and metadata.
        - Embedding will be created from model using resource's own llm model.
        - Every record's id, embedding, metadata info will be add to separate arrays.
        - Collection will be added to ChromaDB as ids, data as texts, embeddings as embeddings, metadatas.
      + If mode is update:
        - All collections will be deleted
        - Mode create will be ran
    - Every resource types properties described as below:
      + Google Drive
        metadata: {
          name,
          path,
          type: picture,
          timestamp
        }
        chunk type: Per image
        chunk tool / transformer: Hugging Face's CLIP
      + Spotify
        metadata: {
          name,
          musician,
          album
          type: song,
          timestamp
        }
        chunk type: per song. One document per song, no splitter.
        transformer: multilingual-e5-small
      + letterboxd, TMDB
        metadata: {
          name,
          director, 
          musician,
          genre,
          timestamp,
          type: text
        }
        chunk type: per movie. One document per movie, no splitter.
        transformer: multilingual-e5-small
      + Notion
        metadata: {
          name,
          path,
          type: text,
          timestamp
        }
        chunk type: per note. Only long notes are split: notes over 2000 characters, with 200 characters overlap.
        chunk tool: LangChainTextSplitter
        transformer: multilingual-e5-small

    # rag_client
      - Functions described as below
        + init
          It will cache ChromaDB collection.
          So, there will be Singleton object which is called collection.
        + retrieve
          It will take word as parameter
          It will use below methodologies to get better result
            top_k: 20
            similarity threshold: one per collection, RAG_TEXT_THRESHOLD (0.72 for multilingual-e5-small, whose similarities sit between about 0.7 and 0.9; 0.5 for Qwen3 and unknown models) and RAG_IMAGE_THRESHOLD (0.25). Similarity is 1 - cosine distance.
          The queries are made without Gemini: the word, its meaning, and "<word>: <meaning>". This saves a Gemini call (about 1 s and a share of the quota) per word.
          Every query will be embedded twice:
            Text collection: sentence-transformers library and Qwen3-Embedding-0.6B.
            Image collection: CLIP's text encoder.
          Using singleton collection object's query method with each embedded query, it will get related data
          Results of the queries are merged by stored item (the best similarity stays), the most similar first, at most top_k.
          A result below the threshold is kept when it is within 0.02 of the best result of its query, but never below the threshold minus 0.08.
          It will retrieve embeds from both image (CLIP's), text (Qwen's) collection. It will return 2 collections.

        + generate
          It will take words as parameter
          It takes the words with their translations from the request body.
          Using loop, it will sends word to retrieve function
          It will create response returning data (2 collections) from retrieve function using llm_client's generate function

    # llm_client
    - File will be use to create response of RAG system
    - It will consist of only generate function
    - Response methods will be story, picture, quote, music, movie reference.
    - Response method will be chosen randomly by the code: story, quote, film reference, photo (picture) or music. It is sent to Gemini as "available_methods": ["<chosen>"], so the prompt files are not changed.
    - If the answer is insufficient_context, invalid or an error, one other random method is tried once. Then, as a last fallback, one more Gemini call (prompts/llm_example.txt) asks for a plain example sentence of the word, stored as { method: "example", title, content, source_reference: null } and shown like a story; only when that fails too the word gets no content. A Gemini call that retried or took 8 s or more is logged with its requests and waits. The retry uses the same retrieved context and searches nothing again, so a word costs 2 Gemini calls (queries, content) and 3 when the first method fails. The search queries of a word and meaning are kept (256 at most), so asking again costs no call; a fallback query is not kept. Story, quote and film reference are not chosen when no text was retrieved; then only photo and music are tried.
    - Each prompt file is read once, on its first use. Words are generated one after another, because of the free-tier rate limits.
    - The answer is stored as a JSON string. Text methods: {"method","title","content","source_reference"}. photo: {"method","image_url"}. music: {"method","song_title","artist","song_url","lyrics_excerpt"}. Links must be https, except a Drive photo's data:image/jpeg URL.
    - Photo is the Learner's own Google Drive image when Gemini chooses one (5b); otherwise a web image found by Openverse for a short English phrase Gemini writes. Gemini does not search the web (amended 2026-11-27: the google_search tool was refused with 429 on the free tier).
    - Drive images above RAG_IMAGE_THRESHOLD are sent to Gemini as {"image_url": "drive:<n>", "name", "path"}, without image data. When Gemini answers image_url "drive:<n>", the content's image_url is that image's JPEG as a data:image/jpeg;base64 URL. Otherwise image_url must be https.
    - Response will create using Google AI Studio API and gemini-3.8-flash model. Model name and search tool name were verified on 2026-11-13: gemini-3.8-flash and google_search.
    - Model will keep as parameter
    - If response method is photo or music, /prompts/llm_suggest.txt file's content will be used as prompt, without tools. Gemini only suggests: photo is {"image_url": "drive:<n>"} or {"image_query": "<short English phrase>"}; music is {"song_title","artist"}, from the retrieved Spotify songs when one fits, otherwise a well-known song. Gemini writes no link and no lyrics.
      The code finds the real thing: web_finders.OpenverseImageFinder takes the first https image of the phrase from Openverse (openly licensed, no key); web_finders.SpotifySongFinder searches Spotify (client credentials flow, SPOTIFY_CLIENT_ID and SPOTIFY_CLIENT_SECRET) and accepts a result only when its title and artist contain the suggested ones. No image or no song found, or a missing Spotify client, is a failed method and the retry rule applies.
      A music Content has lyrics_excerpt null (the card shows it only when there is one).
      If it is not, /prompts/llm.txt file's content will be used.


    # evaluation
    - It will be second version of this project. So, details will be described later.
    - It will be evaluate generate results.
    - It will contains ragas and custom metrics.
    - It will use ragas library for base metrics.


    # engine
    - There will be API both .NET and python. This file will keep python api's created by fastapi. 
    - APIs listed as below
      + GetWordContent
        POST /GetWordContent with { "words": [{ "name", "translation" }] } (1 to 50 words). Names are answered exactly as sent; the same trimmed name and translation is generated once.
        It will get response of rag_client's generate function and answer [{ "name", "translation", "content", "timings": [{ "step", "seconds" }] }]. A word without content is left out.
        timings are the seconds of each step that made the content (Gemini calls, rate limit waits, the limiter wait, the text and image search, the Openverse and Spotify lookups); the last step, total, is the whole word. The card's back shows them with the browser's round trip.
        Every Gemini call goes through one limiter of 12 requests a minute (the free tier allows 15), so no call is answered 429.
        NVIDIA is the first provider when RAG_NVIDIA_API_KEY is set (model RAG_NVIDIA_MODEL, nvidia/nemotron-3.5-bolt-e4b when empty; its own limiter of 30 requests a minute). When NVIDIA is not set, is rate limited or fails, Gemini answers the same question, through the limiter above. Steps are named "nvidia: <prompt>" and "gemini: <prompt>".
        The method is chosen from what retrieval found: story, quote or film reference for found text, photo for found Drive images; music and the web photo are used when nothing was found or the found ones failed.
        A background worker makes the content of the Rotation's words that have none (not all words, to stay under Gemini's daily quota), while no request ran for 15 s and the limiter has requests to spare, and stores it in the Words table, so a card finds its content ready. It starts with the engine; it does nothing without the FUXI_DB_* values.
        Words are told apart by name and translation, so two Words with the same name and different translations get their own content.
        While a build runs, it answers 503.
      + Init_RAG
        POST /Init_RAG. If the collections have data, it answers 200 {"status":"ready"}.
        Otherwise it starts one background build (embedding_pipeline mode create, then rag_client.init) and answers 202 {"status":"building"}.
        A call during a build does not start a second one. A build is ready only when it ended completely (a marker on fuxi_text); a build that stopped partway is started again.
        If the last build found nothing or a source failed, it answers 200 {"status":"empty"} and does not build again until RAG_REBUILD_COOLDOWN_MINUTES (10) have passed, the engine restarts or Update_Collections runs.
        Every build, the first one included, writes into staging collections. The old collections are renamed aside, the new ones renamed into place, and the old ones deleted last; a failure moves the old ones back.
      + Update_Collections
        POST /Update_Collections. It will trigger embedding_pipeline with mode update argument and answer 200 when the rebuild ends.
        Every source is read and embedded into staging collections first. The old collections are replaced only when every source succeeded; otherwise they are kept and it answers 502.
        It waits for running GetWordContent requests; new ones answer 503 meanwhile.
        It will update rag_client's Singleton collection object
        While another build runs, it answers 503.


  # TEST
  - Test Driven Development will be used. Workflow is at /standards/workflow.md.
  - Test frameworks:
    .NET: xUnit and FluentAssertions
    Frontend: Vitest and React Testing Library
    Python: pytest
  - Database tests use a separate local PostgreSQL test database. It is recreated before test run.
  - Time based rules are tested with a fake clock (.NET TimeProvider).
  - External APIs and Gemini are tested with recorded responses. Live API tests run only when enabled.
  - Test scenarios are saved at /infrastructure/test/scenarios. Test results are saved at /infrastructure/test/results.
  - Test configs are kept at separate env files.
  - Code quality is checked with Claude Code's built-in code review.
