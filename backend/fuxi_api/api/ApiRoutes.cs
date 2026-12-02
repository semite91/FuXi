namespace FuXi.Api;

/// <summary>The route of every API endpoint. Each name matches project.md.</summary>
public static class ApiRoutes
{
    public const string PREFIX = "/api";

    public const string GOOGLE_LOGIN_START = PREFIX + "/GoogleLoginStart";
    public const string GOOGLE_LOGIN_CALLBACK = PREFIX + "/GoogleLoginCallback";
    public const string GET_CURRENT_USER = PREFIX + "/GetCurrentUser";

    public const string GET_CARD_WORDS = PREFIX + "/GetCardWords";
    public const string GET_WORDS_BY_ACTIVE = PREFIX + "/GetWordsByActive";
    public const string GET_WORD_HISTORY = PREFIX + "/GetWordHistory";
    public const string GET_WORDS_BY_FILTER = PREFIX + "/GetWordsByFilter";
    public const string UPDATE_WORD_CONTENT = PREFIX + "/UpdateWordContent";
    public const string CLEAR_WORD_CONTENT = PREFIX + "/ClearWordContent";
    public const string UPDATE_WORD_KNOWN_STATUS = PREFIX + "/UpdateWordKnownStatus";
    public const string UPDATE_IS_REINFORCEMENT = PREFIX + "/UpdateIsReinforcement";

    public const string GET_CONFIGS = PREFIX + "/GetConfigs";
    public const string UPDATE_CONFIG = PREFIX + "/UpdateConfig";
    public const string UPDATE_NOTIFICATION_PERIOD = PREFIX + "/UpdateNotificationPeriod";

    public const string GET_SCHEDULE = PREFIX + "/GetSchedule";
    public const string UPDATE_SCHEDULE = PREFIX + "/UpdateSchedule";
    public const string DELETE_SCHEDULE = PREFIX + "/DeleteSchedule";

    public const string GET_VAPID_PUBLIC_KEY = PREFIX + "/GetVapidPublicKey";
    public const string SAVE_PUSH_SUBSCRIPTION = PREFIX + "/SavePushSubscription";

    public const string NOTION_CONNECT = PREFIX + "/NotionConnect";
    public const string NOTION_CALLBACK = PREFIX + "/NotionCallback";
    public const string GET_NOTION_CONNECTION = PREFIX + "/GetNotionConnection";

    public const string GOOGLE_DRIVE_CONNECT = PREFIX + "/GoogleDriveConnect";
    public const string GOOGLE_DRIVE_CALLBACK = PREFIX + "/GoogleDriveCallback";
    public const string GET_GOOGLE_DRIVE_CONNECTION = PREFIX + "/GetGoogleDriveConnection";
    public const string UPDATE_GOOGLE_DRIVE_FOLDER = PREFIX + "/UpdateGoogleDriveFolder";

    public const string SPOTIFY_CONNECT = PREFIX + "/SpotifyConnect";
    public const string SPOTIFY_CALLBACK = PREFIX + "/SpotifyCallback";
    public const string GET_SPOTIFY_CONNECTION = PREFIX + "/GetSpotifyConnection";
    public const string UPDATE_SPOTIFY_PLAYLIST = PREFIX + "/UpdateSpotifyPlaylist";

    public const string GET_LETTERBOXD_LIKES = PREFIX + "/GetLetterboxdLikes";
    public const string UPLOAD_LETTERBOXD_LIKES = PREFIX + "/UploadLetterboxdLikes";
}
