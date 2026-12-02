using System.Collections.Concurrent;

namespace FuXi.Api.Push;

/// <summary>
/// When each User was last handled by the timed task. The one trigger repeats at the smallest period of all Users, so a
/// User with a longer period is skipped until its own period has passed. A restart forgets it, and every User is due.
/// </summary>
public sealed class NotificationRunLog
{
    // Quartz fires a little early or late, so a run a few seconds short of the period still counts as due.
    private static readonly TimeSpan TOLERANCE = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> lastRuns = new();

    public bool IsDue(Guid userId, DateTimeOffset now, TimeSpan period) =>
        !lastRuns.TryGetValue(userId, out var lastRun) || now - lastRun >= period - TOLERANCE;

    public void Record(Guid userId, DateTimeOffset now) => lastRuns[userId] = now;
}
