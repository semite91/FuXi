using System.Net;
using FluentAssertions;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using FuXi.Api.Push;
using Microsoft.EntityFrameworkCore;
using Xunit;
using PushServiceClientException = Lib.Net.Http.WebPush.PushServiceClientException;

namespace FuXi.Api.Tests.Api.Push;

/// <summary>Phase 11 section F (test_scenarios_2026_12_02_15_30): the timed task works for each User alone.</summary>
[Collection(nameof(SmokeTests))]
public sealed class NotificationPerUserTests : IDisposable
{
    private const string FCM_ENDPOINT = "https://fcm.googleapis.com/fcm/send/owner";
    private const string MOZILLA_ENDPOINT = "https://updates.push.services.mozilla.com/wpush/v2/other";
    private const string OWNER_WORD = "ownerword";
    private const string OTHER_WORD = "otherword";
    private const string DEFAULT_START = "00:00";
    private const string DEFAULT_END = "23:59";
    private const int WINDOW_HOURS = 1;
    private const int FAR_DAYS = 2;
    private const int SMALL_PERIOD = 15;
    private const int LARGE_PERIOD = 30;

    private static readonly DateTimeOffset Now = TestData.Now;

    private readonly DatabaseApi api = new();
    private readonly Guid otherId;

    public NotificationPerUserTests()
    {
        api.Settings[VapidSettings.PUBLIC_KEY_KEY] = "public-key-of-a-test";
        api.Settings[VapidSettings.PRIVATE_KEY_KEY] = "private-key-of-a-test";
        api.Settings[VapidSettings.SUBJECT_KEY] = "mailto:learner@fuxi.test";
        otherId = api.AddUser();
    }

    [Fact]
    public async Task EachSubscriptionReceivesOnlyItsOwnUsersWords()
    {
        // F1
        var (ownerWord, otherWord) = ArrangeBothUsersWithDueWord();
        OpenWindowFor(null);
        OpenWindowFor(otherId);

        await api.SendDueWordsAsync();

        var sent = api.PushSender.Sent;
        sent.Should().HaveCount(2);
        PayloadTo(FCM_ENDPOINT).Should().Contain(ownerWord.Id.ToString()).And.NotContain(otherWord.Id.ToString());
        PayloadTo(MOZILLA_ENDPOINT).Should().Contain(otherWord.Id.ToString()).And.NotContain(ownerWord.Id.ToString());
    }

    [Fact]
    public async Task OnlyTheUserInsideItsWindowIsSent()
    {
        // F2
        ArrangeBothUsersWithDueWord();
        api.ArrangeAs(otherId, context => TestData.AddSchedule(context, Now.AddDays(FAR_DAYS), Now.AddDays(FAR_DAYS + 1)));
        OpenWindowFor(null);

        await api.SendDueWordsAsync();

        api.PushSender.Sent.Select(push => push.Subscription.Endpoint).Should().Equal(FCM_ENDPOINT);
    }

    [Fact]
    public async Task AUserWithoutScheduleUsesItsOwnDefaultTimesAndAnotherUsesItsWindows()
    {
        // F3
        ArrangeBothUsersWithDueWord();
        api.Arrange(context => TestData.AddSchedule(context, Now.AddDays(FAR_DAYS), Now.AddDays(FAR_DAYS + 1)));
        api.ArrangeAs(otherId, context =>
        {
            SetTimeConfig(context, ConfigCodes.NOTIFICATION_START_TIME, DEFAULT_START);
            SetTimeConfig(context, ConfigCodes.NOTIFICATION_END_TIME, DEFAULT_END);
        });

        await api.SendDueWordsAsync();

        api.PushSender.Sent.Select(push => push.Subscription.Endpoint).Should().Equal(MOZILLA_ENDPOINT);
    }

    [Fact]
    public async Task AUserWithoutSubscriptionKeepsItsRotationUntouched()
    {
        // F4
        api.Arrange(context => TestData.AddWord(context, OWNER_WORD));
        api.ArrangeAs(otherId, context => TestData.AddWord(context, OTHER_WORD));
        api.Arrange(context => TestData.AddPushSubscription(context, FCM_ENDPOINT));
        OpenWindowFor(null);

        await api.SendDueWordsAsync();

        api.Read(context => context.RotatedWords.Count()).Should().Be(1);
        api.ArrangeAs(otherId, context => context.RotatedWords.Count()).Should().Be(0);
    }

    [Fact]
    public async Task OneUsersFailedPushDoesNotStopTheOther()
    {
        // F5
        ArrangeBothUsersWithDueWord();
        OpenWindowFor(null);
        OpenWindowFor(otherId);
        api.PushSender.FailFor(FCM_ENDPOINT, new HttpRequestException("push service down"));

        await api.SendDueWordsAsync();

        api.PushSender.Sent.Select(push => push.Subscription.Endpoint).Should().BeEquivalentTo(FCM_ENDPOINT, MOZILLA_ENDPOINT);
    }

    [Fact]
    public async Task TriggerRepeatsAtTheSmallestPeriodOfAllUsers()
    {
        // F6
        api.ArrangeAs(otherId, context => TestData.SetConfig(context, TestData.NOTIFICATION_PERIOD_CODE, LARGE_PERIOD));
        api.Arrange(context => TestData.SetConfig(context, TestData.NOTIFICATION_PERIOD_CODE, SMALL_PERIOD));

        api.Read(context => NotificationPeriod.ReadSmallestMinutesAsync(context, TestContext.Current.CancellationToken).GetAwaiter().GetResult())
            .Should().Be(SMALL_PERIOD);
        api.Arrange(context => TestData.SetConfig(context, TestData.NOTIFICATION_PERIOD_CODE, LARGE_PERIOD + LARGE_PERIOD));
        api.Read(context => NotificationPeriod.ReadSmallestMinutesAsync(context, TestContext.Current.CancellationToken).GetAwaiter().GetResult())
            .Should().Be(LARGE_PERIOD);
    }

    [Fact]
    public async Task GoneSubscriptionIsDeletedForItsUserOnly()
    {
        // F7
        ArrangeBothUsersWithDueWord();
        OpenWindowFor(null);
        OpenWindowFor(otherId);
        api.PushSender.FailFor(FCM_ENDPOINT, new PushServiceClientException("gone", HttpStatusCode.Gone));

        await api.SendDueWordsAsync();

        api.Read(context => context.PushSubscriptions.Count()).Should().Be(0);
        api.ArrangeAs(otherId, context => context.PushSubscriptions.Count()).Should().Be(1);
    }

    [Fact]
    public async Task AUserWithALongerPeriodIsSkippedUntilItsOwnPeriodPassed()
    {
        // review 7: the trigger runs at the smallest period, the other User asked for a longer one.
        ArrangeBothUsersWithDueWord();
        OpenWindowFor(null);
        OpenWindowFor(otherId);
        api.ArrangeAs(otherId, context => TestData.SetConfig(context, TestData.NOTIFICATION_PERIOD_CODE, LARGE_PERIOD));
        await api.SendDueWordsAsync();
        api.PushSender.Sent.Should().HaveCount(2);

        api.Clock.Advance(TimeSpan.FromMinutes(SMALL_PERIOD));
        await api.SendDueWordsAsync();

        api.PushSender.Sent.Select(push => push.Subscription.Endpoint).Skip(2).Should().NotContain(MOZILLA_ENDPOINT);
    }

    public void Dispose() => api.Dispose();

    private (UserWord Owner, UserWord Other) ArrangeBothUsersWithDueWord()
    {
        var owner = api.Arrange(context =>
        {
            TestData.AddPushSubscription(context, FCM_ENDPOINT);

            return TestData.AddRotatedWord(context, TestData.AddWord(context, OWNER_WORD));
        });
        var other = api.ArrangeAs(otherId, context =>
        {
            TestData.AddPushSubscription(context, MOZILLA_ENDPOINT);

            return TestData.AddRotatedWord(context, TestData.AddWord(context, OTHER_WORD));
        });

        return (new UserWord { Id = owner.UserWordId }, new UserWord { Id = other.UserWordId });
    }

    private void OpenWindowFor(Guid? userId)
    {
        void Add(FuXiDbContext context) => TestData.AddSchedule(context, Now.AddHours(-WINDOW_HOURS), Now.AddHours(WINDOW_HOURS));
        if (userId is null)
        {
            api.Arrange(Add);
        }
        else
        {
            api.ArrangeAs(userId.Value, Add);
        }
    }

    private string PayloadTo(string endpoint) => api.PushSender.Sent.Single(push => push.Subscription.Endpoint == endpoint).Payload;

    private static void SetTimeConfig(FuXiDbContext context, string code, string value) =>
        context.Configs.Where(config => config.Code == code).ExecuteUpdate(setters => setters.SetProperty(config => config.Value, value));
}
