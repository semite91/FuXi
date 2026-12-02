using Microsoft.IdentityModel.JsonWebTokens;

namespace FuXi.Api.Auth;

/// <summary>
/// What Google says about the person who logged in. The ID token comes straight from Google's token endpoint over
/// HTTPS, so its signature is not checked again (Google's documented way for the server-side code flow).
/// </summary>
public sealed record GoogleProfile(string Email, string Name, string? Picture)
{
    private const string EMAIL_CLAIM = "email";
    private const string EMAIL_VERIFIED_CLAIM = "email_verified";
    private const string NAME_CLAIM = "name";
    private const string PICTURE_CLAIM = "picture";

    /// <summary>The profile, or null when the token is unreadable, has no email or the email is not verified.</summary>
    public static GoogleProfile? TryRead(string idToken)
    {
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(idToken))
        {
            return null;
        }

        var token = handler.ReadJsonWebToken(idToken);
        var email = token.TryGetPayloadValue<string>(EMAIL_CLAIM, out var emailValue) ? emailValue : null;
        var isVerified = token.TryGetPayloadValue<bool>(EMAIL_VERIFIED_CLAIM, out var verifiedValue) && verifiedValue;
        if (string.IsNullOrWhiteSpace(email) || !isVerified)
        {
            return null;
        }

        var name = token.TryGetPayloadValue<string>(NAME_CLAIM, out var nameValue) && !string.IsNullOrWhiteSpace(nameValue) ? nameValue : email;
        var picture = token.TryGetPayloadValue<string>(PICTURE_CLAIM, out var pictureValue) ? pictureValue : null;

        return new GoogleProfile(email, name, picture);
    }
}
