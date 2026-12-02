using System.Security.Claims;
using FuXi.Api.Database.Entities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FuXi.Api.Auth;

/// <summary>Makes the session token the app sends as a Bearer header: a JWT signed with HS256.</summary>
public sealed class SessionToken(SessionKey sessionKey, TimeProvider timeProvider)
{
    public const string PICTURE_CLAIM = "picture";
    public const string ISSUER = "FuXi";
    public const string AUDIENCE = "FuXi";

    /// <summary>How long a session lasts. There is no refresh: after it the Learner logs in again.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromDays(30);

    /// <summary>The token of a User. Null when the secret is missing.</summary>
    public string? Create(User user, string? pictureAddress)
    {
        var key = sessionKey.Key;
        if (key is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim(PICTURE_CLAIM, pictureAddress ?? string.Empty)]),
            Issuer = ISSUER,
            Audience = AUDIENCE,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + LIFETIME,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
