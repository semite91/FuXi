using System.Text;
using System.Text.Json;
using FuXi.Api.Auth;
using FuXi.Api.GoogleDrive;
using FuXi.Api.Tests.Api.GoogleDrive;
using FuXi.Api.Tests.Api.Notion;
using Microsoft.AspNetCore.WebUtilities;

namespace FuXi.Api.Tests.Api.Auth;

/// <summary>The values every Google login test shares. None of them is a real secret.</summary>
public static class LoginTestData
{
    public const string LOGIN_REDIRECT_URI = "http://localhost:5000/api/GoogleLoginCallback";
    public const string APP_URL = NotionTestData.APP_URL;
    public const string CODE = "login-code-of-a-test";
    public const string EMAIL = "newuser@example.com";
    public const string NAME = "New User";
    public const string PICTURE = "https://lh3.googleusercontent.com/a/picture-of-a-test";
    public const string FAILED_ADDRESS = APP_URL + "/login?error=failed";
    public const string DENIED_ADDRESS = APP_URL + "/login?error=denied";
    public const string COMPLETE_ADDRESS = APP_URL + "/login/complete";
    public const string AUTHORIZE_ADDRESS = "https://accounts.google.com/o/oauth2/v2/auth";

    /// <summary>A host without a database whose every login key has a value.</summary>
    public static NowApiSettings ConfiguredSettings() => GoogleDriveTestData.ConfiguredSettings() with { GoogleLoginRedirectUri = LOGIN_REDIRECT_URI };

    /// <summary>Gives every login key of a database host a value.</summary>
    public static void Configure(Dictionary<string, string?> settings)
    {
        GoogleDriveTestData.Configure(settings);
        settings[AuthSettings.LOGIN_REDIRECT_URI_KEY] = LOGIN_REDIRECT_URI;
    }

    /// <summary>An ID token as Google's token endpoint gives it. The signature is not checked by the API, so it is a dummy.</summary>
    public static string IdToken(string? email = EMAIL, string? name = NAME, string? picture = PICTURE, bool isVerified = true)
    {
        var payload = new Dictionary<string, object?> { ["sub"] = "google-subject-of-a-test", ["email_verified"] = isVerified };
        if (email is not null) { payload["email"] = email; }
        if (name is not null) { payload["name"] = name; }
        if (picture is not null) { payload["picture"] = picture; }

        return $"{Part(new Dictionary<string, object?> { ["alg"] = "RS256", ["typ"] = "JWT" })}.{Part(payload)}.{WebEncoders.Base64UrlEncode("signature"u8.ToArray())}";
    }

    /// <summary>The token endpoint's answer with this ID token.</summary>
    public static string TokenAnswer(string idToken) => JsonSerializer.Serialize(new Dictionary<string, string>
    {
        ["access_token"] = GoogleDriveTestData.ACCESS_TOKEN,
        ["id_token"] = idToken,
        ["scope"] = "openid email profile",
        ["token_type"] = "Bearer",
    });

    private static string Part(Dictionary<string, object?> values) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values)));
}
