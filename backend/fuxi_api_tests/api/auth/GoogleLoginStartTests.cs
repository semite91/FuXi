using System.Net;
using FluentAssertions;
using FuXi.Api.Auth;
using FuXi.Api.GoogleDrive;
using FuXi.Api.Tests.Api.GoogleDrive;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FuXi.Api.Tests.Api.Auth;

/// <summary>Phase 11 section B (test_scenarios_2026_12_02_15_30): GET /api/GoogleLoginStart.</summary>
[Collection(nameof(SmokeTests))]
public sealed class GoogleLoginStartTests
{
    [Fact]
    public async Task StartRedirectsToGoogleWithTheLoginScopesAndState()
    {
        // B1
        using var api = new NowApi(LoginTestData.ConfiguredSettings());
        using var client = api.AnonymousClient();

        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_START);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = response.Headers.Location!;
        location.GetLeftPart(UriPartial.Path).Should().Be(LoginTestData.AUTHORIZE_ADDRESS);
        var query = QueryHelpers.ParseQuery(location.Query);
        query["client_id"].ToString().Should().Be(GoogleDriveTestData.CLIENT_ID);
        query["redirect_uri"].ToString().Should().Be(LoginTestData.LOGIN_REDIRECT_URI);
        query["response_type"].ToString().Should().Be("code");
        query["scope"].ToString().Should().Be("openid email profile");
        query["state"].ToString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task EachStartHasItsOwnState()
    {
        // B2
        using var api = new NowApi(LoginTestData.ConfiguredSettings());
        using var client = api.AnonymousClient();

        var first = await StartStateAsync(client);
        var second = await StartStateAsync(client);

        first.Should().NotBe(second);
    }

    [Fact]
    public async Task StatesOfOtherSourcesAreRefusedByTheLoginAndTheOtherWayRound()
    {
        // B4
        using var api = new NowApi(LoginTestData.ConfiguredSettings() with { NotionClientId = "n", NotionClientSecret = "n", NotionRedirectUri = "http://n" });
        using var client = api.AnonymousClient();
        var loginState = await StartStateAsync(client);
        var driveState = await GoogleDriveConnectTests.ConnectStateAsync(api.Client);

        using var fromDrive = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", driveState));
        using var toDrive = await client.GetApiAsync(ApiRoutes.GOOGLE_DRIVE_CALLBACK, ("code", LoginTestData.CODE), ("state", loginState));

        fromDrive.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        toDrive.Headers.Location.Should().Be(new Uri(GoogleDriveTestData.FAILED_ADDRESS));
        api.Host.Google.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(GoogleDriveSettings.CLIENT_ID_KEY)]
    [InlineData(GoogleDriveSettings.CLIENT_SECRET_KEY)]
    [InlineData(AuthSettings.LOGIN_REDIRECT_URI_KEY)]
    public async Task MissingKeyIsLoggedOnceAndStartFails(string key)
    {
        // B5
        using var api = new NowApi(WithoutKey(key));
        using var client = api.AnonymousClient();

        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_START);

        api.Host.Logs.Of(typeof(AuthSettings).FullName!).Should().ContainSingle()
            .Which.Should().Match<LogEntry>(entry => entry.Level == LogLevel.Error && entry.Message.Contains(key));
        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
    }

    [Fact]
    public async Task MissingSecretIsMadeAndLoginStarts()
    {
        // B5: FUXI_JWT_SECRET is optional; a random one is made.
        using var api = new NowApi(LoginTestData.ConfiguredSettings() with { JwtSecret = null });
        using var client = api.AnonymousClient();

        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_START);

        response.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(LoginTestData.AUTHORIZE_ADDRESS);
        api.Host.Logs.Of(typeof(AuthSettings).FullName!).Should().BeEmpty();
    }

    [Fact]
    public void TooShortSecretIsLoggedLikeAMissingOne()
    {
        // B5
        using var api = new NowApi(LoginTestData.ConfiguredSettings() with { JwtSecret = new string('x', AuthSettings.MIN_SECRET_LENGTH - 1) });

        _ = api.Services;

        api.Host.Logs.Of(typeof(AuthSettings).FullName!).Should().ContainSingle()
            .Which.Message.Should().Contain(AuthSettings.JWT_SECRET_KEY);
    }

    private static NowApiSettings WithoutKey(string key) => key switch
    {
        GoogleDriveSettings.CLIENT_ID_KEY => LoginTestData.ConfiguredSettings() with { GoogleClientId = null },
        GoogleDriveSettings.CLIENT_SECRET_KEY => LoginTestData.ConfiguredSettings() with { GoogleClientSecret = null },
        AuthSettings.LOGIN_REDIRECT_URI_KEY => LoginTestData.ConfiguredSettings() with { GoogleLoginRedirectUri = null },
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, null),
    };

    /// <summary>Calls /api/GoogleLoginStart and returns the state value of its redirect.</summary>
    public static async Task<string> StartStateAsync(HttpClient client)
    {
        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_START);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);

        return QueryHelpers.ParseQuery(response.Headers.Location!.Query)["state"].ToString();
    }
}
