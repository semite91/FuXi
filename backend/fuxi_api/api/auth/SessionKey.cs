using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace FuXi.Api.Auth;

/// <summary>
/// The key that signs the session tokens. FUXI_JWT_SECRET is optional: without it a random secret is made once and
/// added to the env file, so sessions survive a restart. With no env file it lives in memory only, and a restart ends
/// every session. A secret that is set but shorter than <see cref="AuthSettings.MIN_SECRET_LENGTH"/> gives no key.
/// </summary>
public sealed class SessionKey
{
    private const int GENERATED_BYTES = 48;

    public SessionKey(IConfiguration configuration, ILogger<SessionKey> logger)
    {
        var secret = string.IsNullOrWhiteSpace(configuration[AuthSettings.JWT_SECRET_KEY])
            ? Generate(logger)
            : AuthSettings.ReadSecret(configuration);
        Key = secret is null ? null : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }

    /// <summary>The key, or null when the configured secret is too short.</summary>
    public SymmetricSecurityKey? Key { get; }

    private static string Generate(ILogger logger)
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(GENERATED_BYTES));
        var isSaved = EnvironmentFile.TryAppend(AuthSettings.JWT_SECRET_KEY, secret);
        logger.LogInformation(
            "{Key} was empty, so a random one was made{Saved}.",
            AuthSettings.JWT_SECRET_KEY,
            isSaved ? " and added to the env file" : "; it is kept in memory, so a restart ends every session");

        return secret;
    }
}
