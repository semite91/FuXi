using FuXi.Api.GoogleDrive;
using FuXi.Api.OAuth;

namespace FuXi.Api.Auth;

/// <summary>The .env keys of the Google login and of the session token. They are set once by the Learner.</summary>
public static class AuthSettings
{
    public const string LOGIN_REDIRECT_URI_KEY = "GOOGLE_LOGIN_REDIRECT_URI";
    public const string JWT_SECRET_KEY = "FUXI_JWT_SECRET";
    public const int MIN_SECRET_LENGTH = 32;
    public const string SOURCE_NAME = "Google login";

    public static readonly OAuthClientKeys KEYS = new(GoogleDriveSettings.CLIENT_ID_KEY, GoogleDriveSettings.CLIENT_SECRET_KEY, LOGIN_REDIRECT_URI_KEY);

    /// <summary>The configured Google client for the login, or null when one of its keys is empty.</summary>
    public static OAuthClientOptions? ReadClient(IConfiguration configuration) => OAuthSettings.ReadClient(configuration, KEYS);

    /// <summary>The secret that signs the session tokens, or null when it is empty or shorter than <see cref="MIN_SECRET_LENGTH"/>. An empty one is made by <see cref="SessionKey"/>.</summary>
    public static string? ReadSecret(IConfiguration configuration)
    {
        var secret = configuration[JWT_SECRET_KEY];

        return secret is { Length: >= MIN_SECRET_LENGTH } ? secret : null;
    }

    /// <summary>Logs every empty or too short login key once at startup; the API still starts.</summary>
    public static void LogMissingKeys(IConfiguration configuration, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(typeof(AuthSettings).FullName!);
        OAuthSettings.LogMissingKeys(configuration, logger, SOURCE_NAME, KEYS);
        // An empty secret is not an error: SessionKey makes one. Only a set but too short one is.
        if (!string.IsNullOrWhiteSpace(configuration[JWT_SECRET_KEY]) && ReadSecret(configuration) is null)
        {
            logger.LogError("{Source} cannot work until this .env key is empty or has at least {Length} characters: {Key}.", SOURCE_NAME, MIN_SECRET_LENGTH, JWT_SECRET_KEY);
        }
    }
}
