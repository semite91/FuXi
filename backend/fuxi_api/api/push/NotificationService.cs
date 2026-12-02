using FuXi.Api.Auth;
using FuXi.Api.Configs;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Push;

/// <summary>One run of the timed task: sends each User's Due Words to that User's Push Subscriptions while that User's Notification Window is open.</summary>
public sealed partial class NotificationService(
    FuXiDbContext database,
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    NotificationRunLog runLog,
    TimeProvider timeProvider,
    ILogger<NotificationService> logger)
{
    /// <summary>Sends nothing when VAPID keys are missing. One User's failure never stops the other Users.</summary>
    public async Task SendDueWordsAsync(CancellationToken cancellationToken)
    {
        // Checked first: without keys nothing can be signed, so the Rotation is left alone.
        var vapid = VapidSettings.ReadDetails(configuration);
        if (vapid is null)
        {
            LogVapidKeysMissing(logger);
            return;
        }

        foreach (var userId in await UsersWithSubscriptionsAsync(cancellationToken))
        {
            await SendToUserAsync(userId, vapid, cancellationToken);
        }
    }

    // A User without a Push Subscription has nobody to send to, so its Rotation is left alone.
    private Task<List<Guid>> UsersWithSubscriptionsAsync(CancellationToken cancellationToken) =>
        database.PushSubscriptions.IgnoreQueryFilters().AsNoTracking().Select(subscription => subscription.UserId).Distinct().ToListAsync(cancellationToken);

    // Each User runs in a scope of its own, so its data is filtered by that User alone.
    private async Task SendToUserAsync(Guid userId, VapidDetails vapid, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<CurrentUser>().Id = userId;
            var now = timeProvider.GetUtcNow();
            if (!await IsDueAsync(scope.ServiceProvider, userId, now, cancellationToken))
            {
                return;
            }

            runLog.Record(userId, now);
            await scope.ServiceProvider.GetRequiredService<UserNotificationService>().SendDueWordsAsync(vapid, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogUserRunFailed(logger, exception, userId);
        }
    }

    // The trigger repeats at the smallest period of all Users; a User is handled only when its own period has passed.
    // An unreadable period counts as due.
    private static async Task<bool> IsDueAsync(IServiceProvider services, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var value = await services.GetRequiredService<FuXiDbContext>().Configs.AsNoTracking()
            .Where(config => config.Code == ConfigCodes.NOTIFICATION_PERIOD)
            .Select(config => config.Value)
            .SingleOrDefaultAsync(cancellationToken);
        var period = value is not null && ConfigValue.TryParseNumber(value, out var minutes) ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero;

        return services.GetRequiredService<NotificationRunLog>().IsDue(userId, now, period);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "VAPID_PUBLIC_KEY or VAPID_PRIVATE_KEY is empty, so no push notification is sent.")]
    private static partial void LogVapidKeysMissing(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "The push notification run of User {UserId} failed.")]
    private static partial void LogUserRunFailed(ILogger logger, Exception exception, Guid userId);
}
