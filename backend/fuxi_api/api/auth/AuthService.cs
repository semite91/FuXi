using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using FuXi.Api.GoogleDrive;
using FuXi.Api.OAuth;
using FuXi.Api.Push;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Auth;

/// <summary>The Google login logic behind the login endpoints.</summary>
public sealed class AuthService(
    FuXiDbContext database,
    IConfiguration configuration,
    OAuthStateStore stateStore,
    GoogleOAuthClient oauthClient,
    SessionKey sessionKey,
    SessionToken sessionToken,
    INotificationTimer notificationTimer,
    TimeProvider timeProvider,
    CurrentUser currentUser,
    ILogger<AuthService> logger)
{
    private const string AUTHORIZE_ADDRESS = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string LOGIN_PATH = "/login";
    private const string COMPLETE_PATH = "/login/complete";
    private const string ERROR_PARAMETER = "error";
    private const string FAILED = "failed";
    private const string DENIED = "denied";
    private const string TOKEN_FRAGMENT = "token";
    private const string LOGIN_SCOPE = "openid email profile";

    /// <summary>The Google address that asks the person to log in, or the login page address with the failure when the keys are not set.</summary>
    public string StartLogin()
    {
        var failedAddress = AppAddress(LOGIN_PATH, FAILED);
        var options = AuthSettings.ReadClient(configuration);
        if (options is null || sessionKey.Key is null)
        {
            return failedAddress;
        }

        return QueryHelpers.AddQueryString(AUTHORIZE_ADDRESS, new Dictionary<string, string?>
        {
            ["client_id"] = options.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = options.RedirectUri,
            ["scope"] = LOGIN_SCOPE,
            ["state"] = stateStore.Create(AuthSettings.SOURCE_NAME),
        });
    }

    /// <summary>Finishes a login Google sent back. Returns the app address the pop-up goes to: the completion page with the token, or the login page with the failure.</summary>
    public async Task<string> HandleCallbackAsync(string? code, string? state, string? error, CancellationToken cancellationToken)
    {
        var options = AuthSettings.ReadClient(configuration);

        // The state is checked first, so it is used up even when the person cancelled on Google.
        if (!stateStore.TryUse(AuthSettings.SOURCE_NAME, state, out _) || options is null)
        {
            return AppAddress(LOGIN_PATH, FAILED);
        }

        if (!string.IsNullOrEmpty(error))
        {
            return AppAddress(LOGIN_PATH, DENIED);
        }

        return string.IsNullOrEmpty(code) ? AppAddress(LOGIN_PATH, FAILED) : await TryLoginAsync(options, code, cancellationToken);
    }

    // The code, the client secret and the tokens are never logged.
    private async Task<string> TryLoginAsync(OAuthClientOptions options, string code, CancellationToken cancellationToken)
    {
        try
        {
            var tokens = await oauthClient.ExchangeAsync(options, code, cancellationToken);
            var profile = string.IsNullOrEmpty(tokens.IdToken) ? null : GoogleProfile.TryRead(tokens.IdToken);
            if (profile is null)
            {
                logger.LogError("Google answered the login without a verified email.");
                return AppAddress(LOGIN_PATH, FAILED);
            }

            var user = await FindOrCreateUserAsync(profile, cancellationToken);
            var token = sessionToken.Create(user, profile.Picture);

            return token is null ? AppAddress(LOGIN_PATH, FAILED) : AppAddress(COMPLETE_PATH, null, token);
        }
        catch (OAuthRequestException exception)
        {
            logger.LogError("{Message}", exception.Message);
        }
        catch (Exception exception) when (OAuthFailures.IsConnectFailure(exception, cancellationToken))
        {
            logger.LogError("The Google login could not be finished: {ErrorType}.", exception.GetType().Name);
        }

        return AppAddress(LOGIN_PATH, FAILED);
    }

    // Emails are kept in lower case, so the same account with another casing is the same User.
    private async Task<User> FindOrCreateUserAsync(GoogleProfile profile, CancellationToken cancellationToken)
    {
        var email = profile.Email.ToLowerInvariant();
        var user = await FindUserAsync(email, cancellationToken);
        if (user is not null)
        {
            return user;
        }

        try
        {
            user = await CreateUserAsync(profile, email, cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another login of the same person created the User first.
            database.ChangeTracker.Clear();

            return await FindUserAsync(email, cancellationToken) ?? throw new InvalidOperationException("The User could not be created.");
        }

        // The trigger repeats at the smallest period of all Users, and the first User may be the one that starts it.
        var smallestMinutes = await NotificationPeriod.ReadSmallestMinutesAsync(database, cancellationToken);
        await notificationTimer.RestartAsync(TimeSpan.FromMinutes(smallestMinutes), CancellationToken.None);

        return user;
    }

    private Task<User?> FindUserAsync(string email, CancellationToken cancellationToken) =>
        database.Users.SingleOrDefaultAsync(user => user.Email.ToLower() == email, cancellationToken);

    // The User, its default settings and a UserWord for every shared Word are saved together, in one transaction.
    private async Task<User> CreateUserAsync(GoogleProfile profile, string email, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = new User { Id = Guid.NewGuid(), Name = profile.Name, Email = email, CreatedDate = timeProvider.GetUtcNow() };
        database.Users.Add(user);
        currentUser.Id = user.Id;
        var configs = ConfigDefaults.Create();
        foreach (var config in configs)
        {
            config.UserId = user.Id;
        }

        database.Configs.AddRange(configs);
        await database.SaveChangesAsync(cancellationToken);
        await database.Database.ExecuteSqlAsync(
            $"INSERT INTO \"UserWords\" (\"UserId\", \"WordId\") SELECT {user.Id}, \"Id\" FROM \"Words\"", cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return user;
    }

    // Without the app address there is no page to send the person back to, so the API answers 500 itself.
    private string AppAddress(string path, string? error, string? token = null)
    {
        var appUrl = OAuthSettings.ReadAppUrl(configuration) ?? throw new ApiException(
            StatusCodes.Status500InternalServerError,
            $"{OAuthSettings.APP_URL_KEY} is not set, so the login cannot return to FuXi.");
        var address = error is null ? appUrl + path : QueryHelpers.AddQueryString(appUrl + path, ERROR_PARAMETER, error);

        // The token goes in the fragment, so it is never sent to a server or written to a log.
        return token is null ? address : $"{address}#{TOKEN_FRAGMENT}={token}";
    }
}
