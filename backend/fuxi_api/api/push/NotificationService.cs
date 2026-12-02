using System.Net;
using FuXi.Api.Configs;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using FuXi.Api.Words;
using PushServiceClientException = Lib.Net.Http.WebPush.PushServiceClientException;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Push;

/// <summary>One run of the timed task: sends the Due Words to every Push Subscription while a Notification Window is open.</summary>
public sealed partial class NotificationService(
    FuXiDbContext database,
    WordService wordService,
    IPushMessageSender pushMessageSender,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<NotificationService> logger)
{
    /// <summary>Sends nothing when VAPID keys are missing, no Notification Window holds now, or no Word is Due.</summary>
    public async Task SendDueWordsAsync(CancellationToken cancellationToken)
    {
        // Checked first: without keys nothing can be signed, so the Rotation is left alone.
        var vapid = VapidSettings.ReadDetails(configuration);
        if (vapid is null)
        {
            LogVapidKeysMissing(logger);
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (!await IsInsideNotificationWindowAsync(now, cancellationToken))
        {
            return;
        }

        var words = await wordService.GetNotificationWordsAsync(now, cancellationToken);
        if (words.Count == 0)
        {
            return;
        }

        // Words that do not fit in one push message stay Due and are sent by a later run.
        var payload = NotificationPayload.Fit(words);
        LogTooLongWords(payload.TooLongWordIds);
        if (payload.Json is null)
        {
            return;
        }

        await SendToSubscriptionsAsync(payload.Json, vapid, cancellationToken);
    }

    // A Word whose name alone is too long for a push message is never sent, so each run warns about it.
    private void LogTooLongWords(IReadOnlyList<Guid> wordIds)
    {
        foreach (var wordId in wordIds)
        {
            LogWordTooLong(logger, wordId, NotificationPayload.MAX_PAYLOAD_BYTES);
        }
    }

    // A window holds now from its StartDate on, up to but not including its EndDate. With no Schedule at all, the default
    // daily period applies, read in the time zone of the server.
    private async Task<bool> IsInsideNotificationWindowAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await database.Schedules.AsNoTracking().AnyAsync(schedule => schedule.StartDate <= now && schedule.EndDate > now, cancellationToken))
        {
            return true;
        }

        if (await database.Schedules.AsNoTracking().AnyAsync(cancellationToken))
        {
            return false;
        }

        var start = await ReadTimeAsync(ConfigCodes.NOTIFICATION_START_TIME, cancellationToken);
        var end = await ReadTimeAsync(ConfigCodes.NOTIFICATION_END_TIME, cancellationToken);
        var time = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeProvider.LocalTimeZone).DateTime);

        return start <= time && time < end;
    }

    // An unreadable value reads as midnight, which makes the default period empty (nothing is sent).
    private async Task<TimeOnly> ReadTimeAsync(string code, CancellationToken cancellationToken)
    {
        var value = await database.Configs.AsNoTracking().Where(config => config.Code == code).Select(config => config.Value).SingleOrDefaultAsync(cancellationToken);

        return value is not null && ConfigValue.TryParseTime(value, out var time) ? time : TimeOnly.MinValue;
    }

    // The pushes run in parallel (a single user has a handful of subscriptions, so they are not bounded) and never touch the
    // DbContext; the subscriptions the push services no longer know are deleted afterwards, in one statement.
    private async Task SendToSubscriptionsAsync(string payload, VapidDetails vapid, CancellationToken cancellationToken)
    {
        var subscriptions = await ReadAllowedSubscriptionsAsync(cancellationToken);
        if (subscriptions.Count == 0)
        {
            return;
        }

        var unknownIds = await SendInParallelAsync(subscriptions, payload, vapid, cancellationToken);
        if (unknownIds.Count > 0)
        {
            // Not cancelled: the answers are already known, and the one short delete must not lose them when the run is stopped.
            await DeleteSubscriptionsAsync(unknownIds, CancellationToken.None);
        }
    }

    // Returns the ids of the subscriptions the push services no longer know.
    private async Task<IReadOnlyList<Guid>> SendInParallelAsync(
        IReadOnlyList<PushSubscription> subscriptions, string payload, VapidDetails vapid, CancellationToken cancellationToken)
    {
        var unknown = await Task.WhenAll(subscriptions.Select(subscription => SendAsync(subscription, payload, vapid, cancellationToken)));

        return subscriptions.Where((_, index) => unknown[index]).Select(subscription => subscription.Id).ToList();
    }

    // An endpoint of an unknown host is skipped, so the backend never calls it.
    private async Task<IReadOnlyList<PushSubscription>> ReadAllowedSubscriptionsAsync(CancellationToken cancellationToken)
    {
        var subscriptions = await database.PushSubscriptions.AsNoTracking().ToListAsync(cancellationToken);
        var allowed = new List<PushSubscription>(subscriptions.Count);
        foreach (var subscription in subscriptions)
        {
            if (PushHosts.IsAllowedEndpoint(subscription.Endpoint))
            {
                allowed.Add(subscription);
            }
            else
            {
                LogEndpointNotAllowed(logger, subscription.Id);
            }
        }

        return allowed;
    }

    // One failing subscription never stops the others, and a cancelled push is one more failure, so every push answers and the
    // deletes still run. Returns true when the push service no longer knows the subscription.
    private async Task<bool> SendAsync(PushSubscription subscription, string payload, VapidDetails vapid, CancellationToken cancellationToken)
    {
        try
        {
            await pushMessageSender.SendAsync(subscription, payload, vapid, cancellationToken);

            return false;
        }
        catch (PushServiceClientException exception) when (IsUnknownToPushService(exception.StatusCode))
        {
            return true;
        }
        catch (Exception exception)
        {
            LogSendFailed(logger, exception, subscription.Id);

            return false;
        }
    }

    // 410 Gone and 404 Not Found: the push service no longer knows the subscription, so it can never be delivered to again.
    private static bool IsUnknownToPushService(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound;

    private Task<int> DeleteSubscriptionsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
        database.PushSubscriptions.Where(subscription => ids.Contains(subscription.Id)).ExecuteDeleteAsync(cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "VAPID_PUBLIC_KEY or VAPID_PRIVATE_KEY is empty, so no push notification is sent.")]
    private static partial void LogVapidKeysMissing(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The name of Word {WordId} alone makes the push message longer than {MaxBytes} bytes, so the Word is skipped.")]
    private static partial void LogWordTooLong(ILogger logger, Guid wordId, int maxBytes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Push Subscription {SubscriptionId} points to a host that is not a known push service; it is skipped.")]
    private static partial void LogEndpointNotAllowed(ILogger logger, Guid subscriptionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Push notification to Push Subscription {SubscriptionId} failed; the subscription is kept.")]
    private static partial void LogSendFailed(ILogger logger, Exception exception, Guid subscriptionId);
}
