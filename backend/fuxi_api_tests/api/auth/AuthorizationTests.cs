using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using FuXi.Api.Auth;
using FuXi.Api.Database.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FuXi.Api.Tests.Api.Auth;

/// <summary>Phase 11 sections D1, D2, D3, D12 and J4 (test_scenarios_2026_12_02_15_30): who may call what.</summary>
[Collection(nameof(SmokeTests))]
public sealed class AuthorizationTests
{
    private const string OTHER_SECRET = "another-test-secret-of-more-than-32-chars";
    private const int EXPIRED_DAYS = 31;

    [Theory]
    [InlineData(ApiRoutes.GET_CARD_WORDS)]
    [InlineData(ApiRoutes.GET_WORDS_BY_ACTIVE)]
    [InlineData(ApiRoutes.GET_WORD_HISTORY)]
    [InlineData(ApiRoutes.GET_WORDS_BY_FILTER)]
    [InlineData(ApiRoutes.GET_CONFIGS)]
    [InlineData(ApiRoutes.GET_SCHEDULE)]
    [InlineData(ApiRoutes.GET_CURRENT_USER)]
    [InlineData(ApiRoutes.NOTION_CONNECT)]
    [InlineData(ApiRoutes.GOOGLE_DRIVE_CONNECT)]
    [InlineData(ApiRoutes.SPOTIFY_CONNECT)]
    [InlineData(ApiRoutes.GET_NOTION_CONNECTION)]
    [InlineData(ApiRoutes.GET_LETTERBOXD_LIKES)]
    public async Task ProtectedGetWithoutTokenIsUnauthorized(string route)
    {
        // D1
        using var api = new NowApi();
        using var client = api.AnonymousClient();

        await client.GetApiAsync(route).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(ApiRoutes.UPDATE_WORD_CONTENT)]
    [InlineData(ApiRoutes.CLEAR_WORD_CONTENT)]
    [InlineData(ApiRoutes.UPDATE_CONFIG)]
    [InlineData(ApiRoutes.UPDATE_SCHEDULE)]
    [InlineData(ApiRoutes.SAVE_PUSH_SUBSCRIPTION)]
    public async Task ProtectedPostWithoutTokenIsUnauthorized(string route)
    {
        // D1
        using var api = new NowApi();
        using var client = api.AnonymousClient();

        await client.PostApiAsync(route, new { }).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenSignedWithAnotherSecretIsUnauthorized()
    {
        // D2, J4
        using var api = new NowApi();
        var foreign = new SessionToken(new SessionKey(Configuration(OTHER_SECRET), NullLogger<SessionKey>.Instance), api.Host.Clock).Create(User(), null)!;
        using var client = ClientWith(api, foreign);

        await client.GetApiAsync(ApiRoutes.GET_CONFIGS).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ExpiredTokenIsUnauthorized()
    {
        // D2
        using var api = new NowApi();
        var token = api.Host.TokenFor(ApiHost.NO_DATABASE_USER_ID);
        api.Host.Clock.Advance(TimeSpan.FromDays(EXPIRED_DAYS));
        using var client = ClientWith(api, token);

        await client.GetApiAsync(ApiRoutes.GET_CONFIGS).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithAlgorithmNoneIsUnauthorized()
    {
        // J4
        using var api = new NowApi();
        var header = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes("{\"alg\":\"none\",\"typ\":\"JWT\"}"));
        var payload = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            $"{{\"sub\":\"{ApiHost.NO_DATABASE_USER_ID}\",\"iss\":\"FuXi\",\"aud\":\"FuXi\",\"exp\":{DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()}}}"));
        using var client = ClientWith(api, $"{header}.{payload}.");

        await client.GetApiAsync(ApiRoutes.GET_CONFIGS).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenOfAUserThatDoesNotExistIsUnauthorized()
    {
        // D2
        using var api = new DatabaseApi();
        using var client = api.ClientOf(Guid.NewGuid());

        await client.GetApiAsync(ApiRoutes.GET_CONFIGS).ShouldBeProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PublicEndpointsNeedNoToken()
    {
        // D3
        using var api = new NowApi(LoginTestData.ConfiguredSettings() with { NotionClientId = "n", NotionClientSecret = "n", NotionRedirectUri = "http://n", SpotifyClientId = "s", SpotifyClientSecret = "s", SpotifyRedirectUri = "http://s" });
        using var client = api.AnonymousClient();

        foreach (var route in new[] { ApiRoutes.GET_VAPID_PUBLIC_KEY, ApiRoutes.GOOGLE_LOGIN_START, ApiRoutes.GOOGLE_LOGIN_CALLBACK, ApiRoutes.NOTION_CALLBACK, ApiRoutes.GOOGLE_DRIVE_CALLBACK, ApiRoutes.SPOTIFY_CALLBACK })
        {
            using var response = await client.GetApiAsync(route);

            response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized, route);
        }
    }

    private static HttpClient ClientWith(NowApi api, string token)
    {
        var client = api.AnonymousClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private static IConfiguration Configuration(string secret) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [AuthSettings.JWT_SECRET_KEY] = secret }).Build();

    private static User User() => new() { Id = ApiHost.NO_DATABASE_USER_ID, Name = "test", Email = "test@fuxi.test" };
}
