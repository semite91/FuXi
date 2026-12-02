using System.Net;
using FluentAssertions;
using FuXi.Api.Auth;
using FuXi.Api.Database.Entities;
using FuXi.Api.GoogleDrive;
using FuXi.Api.Tests.Api.GoogleDrive;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Xunit;

namespace FuXi.Api.Tests.Api.Auth;

/// <summary>Phase 11 section C (test_scenarios_2026_12_02_15_30): GET /api/GoogleLoginCallback.</summary>
[Collection(nameof(SmokeTests))]
public sealed class GoogleLoginCallbackTests : IDisposable
{
    private const string TOKEN_ADDRESS = "https://oauth2.googleapis.com/token";
    private const int SESSION_DAYS = 30;
    private const int EXPIRED_MINUTES = 11;
    private const string CHANGED_VALUE = "35";

    private readonly DatabaseApi api = new();
    private readonly HttpClient client;

    public GoogleLoginCallbackTests()
    {
        LoginTestData.Configure(api.Settings);
        api.Google.AnswerTokenWith(HttpStatusCode.OK, LoginTestData.TokenAnswer(LoginTestData.IdToken()));
        client = api.AnonymousClient();
    }

    [Fact]
    public async Task CodeIsExchangedAtGoogleAndTheIdTokenIsRead()
    {
        // C1
        using var response = await LoginAsync();

        var request = api.Google.Requests.Should().ContainSingle().Subject;
        request.Address.Should().Be(new Uri(TOKEN_ADDRESS));
        var form = QueryHelpers.ParseQuery(request.Body);
        form["code"].ToString().Should().Be(LoginTestData.CODE);
        form["redirect_uri"].ToString().Should().Be(LoginTestData.LOGIN_REDIRECT_URI);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task NewEmailCreatesAUserWithNameEmailAndCreatedDate()
    {
        // C2
        using var response = await LoginAsync();

        var user = api.Read(context => context.Users.AsNoTracking().Single(stored => stored.Email == LoginTestData.EMAIL));
        user.Name.Should().Be(LoginTestData.NAME);
        user.CreatedDate.Should().Be(api.Clock.GetUtcNow());
    }

    [Fact]
    public async Task NewUserGetsTheSixDefaultSettings()
    {
        // C3
        using var response = await LoginAsync();

        var userId = api.Read(context => context.Users.Single(stored => stored.Email == LoginTestData.EMAIL).Id);
        var configs = api.ArrangeAs(userId, context => context.Configs.AsNoTracking().ToList());
        configs.Select(config => (config.Name, config.Code, config.Value, config.InputType)).Should()
            .BeEquivalentTo(ConfigDefaults.Create().Select(config => (config.Name, config.Code, config.Value, config.InputType)));
    }

    [Fact]
    public async Task KnownEmailCreatesNoSecondUserAndKeepsTheSettings()
    {
        // C4
        using var first = await LoginAsync();
        var userId = api.Read(context => context.Users.Single(stored => stored.Email == LoginTestData.EMAIL).Id);
        api.ArrangeAs(userId, context => context.Configs.Where(config => config.Code == ConfigCodes.ROTATION_COUNT)
            .ExecuteUpdate(setters => setters.SetProperty(config => config.Value, CHANGED_VALUE)));

        using var second = await LoginAsync();

        api.Read(context => context.Users.Count(stored => stored.Email == LoginTestData.EMAIL)).Should().Be(1);
        api.ArrangeAs(userId, context => context.Configs.Count()).Should().Be(TestData.SEEDED_CONFIG_COUNT);
        api.ArrangeAs(userId, context => context.Configs.Single(config => config.Code == ConfigCodes.ROTATION_COUNT).Value).Should().Be(CHANGED_VALUE);
    }

    [Fact]
    public async Task PopupGoesToTheCompletionPageWithTheTokenInTheFragment()
    {
        // C5
        using var response = await LoginAsync();

        var location = response.Headers.Location!;
        location.GetLeftPart(UriPartial.Path).Should().Be(LoginTestData.COMPLETE_ADDRESS);
        location.Query.Should().BeEmpty();
        location.Fragment.Should().StartWith("#token=");
    }

    [Fact]
    public async Task TokenHoldsTheUserIdThePictureAndThirtyDays()
    {
        // C6
        using var response = await LoginAsync();

        var token = new JsonWebTokenHandler().ReadJsonWebToken(TokenOf(response));
        var userId = api.Read(context => context.Users.Single(stored => stored.Email == LoginTestData.EMAIL).Id);
        token.Subject.Should().Be(userId.ToString());
        token.GetPayloadValue<string>(SessionToken.PICTURE_CLAIM).Should().Be(LoginTestData.PICTURE);
        new DateTimeOffset(token.ValidTo).Should().Be(api.Clock.GetUtcNow().AddDays(SESSION_DAYS));
    }

    [Fact]
    public async Task TokenOfTheLoginWorksOnAProtectedEndpoint()
    {
        // C6, H8
        using var response = await LoginAsync();
        using var loggedIn = api.ClientWithToken(TokenOf(response));

        var user = await (await loggedIn.GetApiAsync(ApiRoutes.GET_CURRENT_USER)).ReadJsonAsync();

        user.Text("name").Should().Be(LoginTestData.NAME);
        user.Text("email").Should().Be(LoginTestData.EMAIL);
        user.Text("picture").Should().Be(LoginTestData.PICTURE);
    }

    [Fact]
    public async Task CancelledOnGoogleRedirectsToDeniedAndCreatesNoUser()
    {
        // C7
        var state = await GoogleLoginStartTests.StartStateAsync(client);

        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("error", "access_denied"), ("state", state));

        response.Headers.Location.Should().Be(new Uri(LoginTestData.DENIED_ADDRESS));
        api.Google.Requests.Should().BeEmpty();
        api.Read(context => context.Users.Count(stored => stored.Email == LoginTestData.EMAIL)).Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("state-this-api-never-made")]
    public async Task UnknownOrMissingStateRedirectsToFailed(string? state)
    {
        // C8
        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", state));

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        api.Google.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UsedStateIsRefusedTheSecondTime()
    {
        // C8, B3
        var state = await GoogleLoginStartTests.StartStateAsync(client);
        using var first = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", state));

        using var second = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", state));

        first.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(LoginTestData.COMPLETE_ADDRESS);
        second.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
    }

    [Fact]
    public async Task StateIsRefusedAfterTenMinutes()
    {
        // B3, C8
        var state = await GoogleLoginStartTests.StartStateAsync(client);
        api.Clock.Advance(TimeSpan.FromMinutes(EXPIRED_MINUTES));

        using var response = await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", state));

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        api.Google.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(LoginTestData.EMAIL, false)]
    public async Task TokenWithoutAVerifiedEmailRedirectsToFailed(string? email, bool isVerified)
    {
        // C9
        api.Google.AnswerTokenWith(HttpStatusCode.OK, LoginTestData.TokenAnswer(LoginTestData.IdToken(email, isVerified: isVerified)));

        using var response = await LoginAsync();

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        api.Read(context => context.Users.Count(stored => stored.Email != OwnerUser.EMAIL)).Should().Be(0);
    }

    [Fact]
    public async Task TokenAnswerWithoutAnIdTokenRedirectsToFailed()
    {
        // C9
        api.Google.AnswerTokenWith(HttpStatusCode.OK, GoogleDriveTestData.FullTokenAnswer);

        using var response = await LoginAsync();

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GoogleErrorRedirectsToFailedAndLogsNoSecret(HttpStatusCode status)
    {
        // C10
        api.Google.AnswerTokenWith(status, "{}");

        using var response = await LoginAsync();

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        AssertNothingSecretIsLogged();
    }

    [Fact]
    public async Task UnreachableGoogleRedirectsToFailedAndLogsNoSecret()
    {
        // C10
        api.Google.FailTokenWith(new HttpRequestException("unreachable"));

        using var response = await LoginAsync();

        response.Headers.Location.Should().Be(new Uri(LoginTestData.FAILED_ADDRESS));
        AssertNothingSecretIsLogged();
    }

    [Fact]
    public async Task NewUserGetsAUserWordForEveryExistingWord()
    {
        // review 1
        api.Arrange(context => TestData.AddWords(context, 3));

        using var response = await LoginAsync();

        var userId = api.Read(context => context.Users.Single(stored => stored.Email == LoginTestData.EMAIL).Id);
        api.ArrangeAs(userId, context => context.UserWords.Count()).Should().Be(3);
        api.Read(context => context.UserWords.Count()).Should().Be(3);
    }

    [Fact]
    public async Task FirstLoginOfAUserRestartsTheTimerAtTheSmallestPeriod()
    {
        // review 2
        using var response = await LoginAsync();

        api.Timer.Intervals.Should().Equal(TimeSpan.FromMinutes(TestData.SEEDED_NOTIFICATION_PERIOD));
    }

    [Fact]
    public async Task SameEmailWithAnotherCasingIsTheSameUser()
    {
        // review 6
        using var first = await LoginAsync();
        api.Google.AnswerTokenWith(HttpStatusCode.OK, LoginTestData.TokenAnswer(LoginTestData.IdToken(LoginTestData.EMAIL.ToUpperInvariant())));

        using var second = await LoginAsync();

        api.Read(context => context.Users.Count(stored => stored.Email != OwnerUser.EMAIL)).Should().Be(1);
        second.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(LoginTestData.COMPLETE_ADDRESS);
    }

    [Fact]
    public async Task OwnerLoginFindsTheMigratedOwner()
    {
        // C11
        api.Google.AnswerTokenWith(HttpStatusCode.OK, LoginTestData.TokenAnswer(LoginTestData.IdToken(OwnerUser.EMAIL, OwnerUser.NAME)));

        using var response = await LoginAsync();

        api.Read(context => context.Users.Count()).Should().Be(1);
        new JsonWebTokenHandler().ReadJsonWebToken(TokenOf(response)).Subject.Should().Be(OwnerUser.ID.ToString());
    }

    public void Dispose()
    {
        client.Dispose();
        api.Dispose();
    }

    private async Task<HttpResponseMessage> LoginAsync()
    {
        var state = await GoogleLoginStartTests.StartStateAsync(client);

        return await client.GetApiAsync(ApiRoutes.GOOGLE_LOGIN_CALLBACK, ("code", LoginTestData.CODE), ("state", state));
    }

    private static string TokenOf(HttpResponseMessage response) =>
        response.Headers.Location!.Fragment["#token=".Length..];

    private void AssertNothingSecretIsLogged()
    {
        // The framework logs every request address, which holds the code; the app's own entries must not.
        var logged = string.Join('\n', api.Logs.Entries
            .Where(entry => entry.Category.StartsWith("FuXi.Api", StringComparison.Ordinal))
            .Select(entry => entry.Message + entry.Exception));
        logged.Should().NotContain(GoogleDriveTestData.CLIENT_SECRET).And.NotContain(LoginTestData.CODE).And.NotContain(ApiHost.TEST_JWT_SECRET);
    }
}
