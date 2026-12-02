using FuXi.Api.Configs;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Push;

/// <summary>Reads the period the one notification trigger repeats at.</summary>
public static class NotificationPeriod
{
    /// <summary>
    /// The smallest Notification Period of all Users, in minutes. One trigger serves every User, so a User with a longer
    /// period is checked more often than asked for. Throws when no User has a readable period.
    /// </summary>
    public static async Task<int> ReadSmallestMinutesAsync(FuXiDbContext database, CancellationToken cancellationToken)
    {
        var values = await database.Configs.IgnoreQueryFilters().AsNoTracking()
            .Where(config => config.Code == ConfigCodes.NOTIFICATION_PERIOD)
            .Select(config => config.Value)
            .ToListAsync(cancellationToken);
        var minutes = values.Select(value => ConfigValue.TryParseNumber(value, out var number) ? number : (int?)null).OfType<int>().ToList();

        return minutes.Count > 0
            ? minutes.Min()
            : throw new InvalidOperationException($"Config value {ConfigCodes.NOTIFICATION_PERIOD} is missing or is not a whole number.");
    }
}
