using System.Net;
using FluentAssertions;
using FuXi.Api.Database.Entities;
using FuXi.Api.Tests.Api.Notion;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FuXi.Api.Tests.Api.Auth;

/// <summary>Phase 11 sections D4 to D11 and E4 (test_scenarios_2026_12_02_15_30): every User sees and changes only its own rows.</summary>
[Collection(nameof(SmokeTests))]
public sealed class UserIsolationTests : IDisposable
{
    private const string OWNER_WORD = "ownerword";
    private const string OTHER_WORD = "otherword";
    private const string OWNER_CONTENT = "the owner's story";
    private const string FCM_ENDPOINT = "https://fcm.googleapis.com/fcm/send/isolation";
    private const int OTHER_ROTATION_COUNT = 2;
    private const int MANY_OWNER_WORDS = 5;

    private readonly DatabaseApi api = new();
    private readonly Guid otherId;
    private readonly HttpClient other;

    public UserIsolationTests()
    {
        NotionTestData.Configure(api.Settings);
        otherId = api.AddUser();
        other = api.ClientOf(otherId);
    }

    [Fact]
    public async Task WordListsShowOnlyTheOwnWords()
    {
        // D5
        api.Arrange(context => TestData.AddRotatedWords(context, MANY_OWNER_WORDS, OWNER_WORD));
        var otherWord = api.ArrangeAs(otherId, context => TestData.AddRotatedWords(context, 1, OTHER_WORD)[0]);

        var active = await other.GetItemsAsync(ApiRoutes.GET_WORDS_BY_ACTIVE);
        var byFilter = await other.GetItemsAsync(ApiRoutes.GET_WORDS_BY_FILTER, (ApiFields.NAME, OWNER_WORD));
        var ownerByFilter = await other.GetItemsAsync(ApiRoutes.GET_WORDS_BY_FILTER, (ApiFields.NAME, OTHER_WORD));

        active.Ids().Should().Equal(otherWord.Id);
        byFilter.Should().BeEmpty();
        ownerByFilter.Ids().Should().Equal(otherWord.Id);
    }

    [Fact]
    public async Task CardWordsAndHistoryOfAnotherUserAreNotShown()
    {
        // D5
        var ownerWord = api.Arrange(context => TestData.AddRotatedWords(context, 1, OWNER_WORD)[0]);
        api.Arrange(context => TestData.AddHistory(context, ownerWord, true, TestData.Now));

        var cards = await other.GetItemsAsync(ApiRoutes.GET_CARD_WORDS, (ApiFields.WORD_IDS, ownerWord.Id.ToString()));
        using var history = await other.GetApiAsync(ApiRoutes.GET_WORD_HISTORY, (ApiFields.WORD_ID, ownerWord.Id.ToString()));

        cards.Should().BeEmpty();
        history.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WordsOfAnotherUserCannotBeChanged()
    {
        // D6
        var ownerWord = api.Arrange(context => TestData.AddRotatedWord(context, TestData.AddWord(context, OWNER_WORD, content: OWNER_CONTENT)));

        await other.PostApiAsync(ApiRoutes.UPDATE_WORD_CONTENT, new { id = ownerWord.UserWordId, content = "x" }).ShouldBeProblemAsync(HttpStatusCode.NotFound);
        await other.PostApiAsync(ApiRoutes.UPDATE_WORD_KNOWN_STATUS, new { wordId = ownerWord.UserWordId, isKnown = true }).ShouldBeProblemAsync(HttpStatusCode.NotFound);
        await other.PostApiAsync(ApiRoutes.UPDATE_IS_REINFORCEMENT, new { wordId = ownerWord.UserWordId, isReinforcement = true }).ShouldBeProblemAsync(HttpStatusCode.NotFound);
        using var cleared = await other.PostApiAsync(ApiRoutes.CLEAR_WORD_CONTENT, new { });

        cleared.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stored = api.Read(context => context.UserWords.AsNoTracking().Single());
        stored.Content.Should().Be(OWNER_CONTENT);
        stored.IsKnown.Should().BeFalse();
        stored.IsReinforcement.Should().BeFalse();
    }

    [Fact]
    public async Task ConfigsAreReadAndChangedPerUser()
    {
        // D7
        var ownerConfig = api.Read(context => context.Configs.AsNoTracking().Single(config => config.Code == ConfigCodes.ROTATION_COUNT));

        var configs = await other.GetItemsAsync(ApiRoutes.GET_CONFIGS);
        await other.PostApiAsync(ApiRoutes.UPDATE_CONFIG, new { id = ownerConfig.Id, value = "7" }).ShouldBeProblemAsync(HttpStatusCode.NotFound);
        var otherConfigId = configs.Single(config => config.Text(ApiFields.CODE) == ConfigCodes.ROTATION_COUNT).GuidOf(ApiFields.CONFIG_ID);
        using var changed = await other.PostApiAsync(ApiRoutes.UPDATE_CONFIG, new { id = otherConfigId, value = "7" });

        configs.Should().HaveCount(TestData.SEEDED_CONFIG_COUNT);
        configs.Select(config => config.GuidOf(ApiFields.CONFIG_ID)).Should().NotContain(ownerConfig.Id);
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        api.Read(context => context.Configs.AsNoTracking().Single(config => config.Id == ownerConfig.Id).Value).Should().Be(ownerConfig.Value);
    }

    [Fact]
    public async Task SchedulesAreReadChangedAndDeletedPerUser()
    {
        // D8
        var ownerSchedule = api.Arrange(context => TestData.AddSchedule(context, TestData.TimeOfDay(10), TestData.TimeOfDay(12)));
        var otherSchedule = api.ArrangeAs(otherId, context => TestData.AddSchedule(context, TestData.TimeOfDay(10), TestData.TimeOfDay(12)));
        var period = new[] { (ApiFields.PERIOD, (string?)TestData.Iso(TestData.TimeOfDay(0))), (ApiFields.PERIOD, TestData.Iso(TestData.TimeOfDay(23))) };

        var items = await other.GetItemsAsync(ApiRoutes.GET_SCHEDULE, period);
        await other.DeleteApiAsync(ApiRoutes.DELETE_SCHEDULE, (ApiFields.ID, ownerSchedule.Id.ToString())).ShouldBeProblemAsync(HttpStatusCode.NotFound);
        await other.PostApiAsync(ApiRoutes.UPDATE_SCHEDULE, new { id = ownerSchedule.Id, startDate = TestData.TimeOfDay(13), endDate = TestData.TimeOfDay(14) })
            .ShouldBeProblemAsync(HttpStatusCode.NotFound);

        items.Ids().Should().Equal(otherSchedule.Id);
        api.Read(context => context.Schedules.IgnoreQueryFilters().Count()).Should().Be(2);
        api.Read(context => context.Schedules.Single().StartDate).Should().Be(TestData.TimeOfDay(10));
    }

    [Fact]
    public async Task ConnectionsOfAnotherUserAreNotShown()
    {
        // D9
        api.Arrange(context =>
        {
            context.Settings.AddRange(
                new Setting { Code = SettingCodes.NOTION_ACCESS_TOKEN, Value = "secret" },
                new Setting { Code = SettingCodes.NOTION_WORKSPACE_NAME, Value = "Owner" });
            context.SaveChanges();
        });

        var connection = await (await other.GetApiAsync(ApiRoutes.GET_NOTION_CONNECTION)).ReadJsonAsync();

        connection.Flag(ApiFields.IS_CONNECTED).Should().BeFalse();
    }

    [Fact]
    public async Task SignInOfAUserSavesTheTokensForThatUserWithoutATokenOnTheCallback()
    {
        // D4
        var state = await NotionConnectTests.ConnectStateAsync(other);
        using var anonymous = api.AnonymousClient();

        using var callback = await anonymous.GetApiAsync(ApiRoutes.NOTION_CALLBACK, ("code", NotionTestData.CODE), ("state", state));

        callback.Headers.Location.Should().Be(new Uri(NotionTestData.CONNECTED_ADDRESS));
        api.ArrangeAs(otherId, context => context.Settings.Count(setting => setting.Code == SettingCodes.NOTION_ACCESS_TOKEN)).Should().Be(1);
        api.Read(context => context.Settings.Count()).Should().Be(0);
    }

    [Fact]
    public async Task RotationOfAUserIsFilledFromItsOwnWordsAndItsOwnRotationCount()
    {
        // D10
        api.Arrange(context => TestData.AddWords(context, MANY_OWNER_WORDS, OWNER_WORD));
        api.ArrangeAs(otherId, context =>
        {
            TestData.AddWords(context, MANY_OWNER_WORDS, OTHER_WORD);
            TestData.SetConfig(context, TestData.ROTATION_COUNT_CODE, OTHER_ROTATION_COUNT);
        });

        var active = await other.GetItemsAsync(ApiRoutes.GET_WORDS_BY_ACTIVE);

        active.Should().HaveCount(OTHER_ROTATION_COUNT);
        api.Read(context => context.RotatedWords.Count()).Should().Be(0);
    }

    [Fact]
    public async Task PushSubscriptionBelongsToTheUserWhoSavedItAndMovesWithTheBrowser()
    {
        // D11
        var body = new { endpoint = FCM_ENDPOINT, p256dh = "key", auth = "auth" };

        using var savedByOther = await other.PostApiAsync(ApiRoutes.SAVE_PUSH_SUBSCRIPTION, body);
        api.ArrangeAs(otherId, context => context.PushSubscriptions.Single().UserId).Should().Be(otherId);
        using var savedByOwner = await api.Client.PostApiAsync(ApiRoutes.SAVE_PUSH_SUBSCRIPTION, body);

        savedByOther.StatusCode.Should().Be(HttpStatusCode.OK);
        savedByOwner.StatusCode.Should().Be(HttpStatusCode.OK);
        api.Read(context => context.PushSubscriptions.Single().UserId).Should().Be(OwnerUser.ID);
    }

    [Fact]
    public async Task WordResponsesKeepTheirFieldsAndShowTheUserWordId()
    {
        // E4
        var word = api.Arrange(context => TestData.AddRotatedWords(context, 1, OWNER_WORD)[0]);

        var cards = await api.Client.GetItemsAsync(ApiRoutes.GET_CARD_WORDS, (ApiFields.WORD_IDS, word.Id.ToString()));

        cards.Single().FieldNames().Should().BeEquivalentTo(ApiFields.CARD_WORD_FIELDS);
        cards.Ids().Should().Equal(word.Id);
    }

    public void Dispose()
    {
        other.Dispose();
        api.Dispose();
    }
}
