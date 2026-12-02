using FuXi.Api.Auth;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using FuXi.Api.Push;
using FuXi.Api.Tests.Database;
using FuXi.Api.Words;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FuXi.Api.Tests.Api;

/// <summary>
/// Starts the API on the database of .env.test. The first use recreates and migrates that database,
/// or skips the calling test when .env.test is missing.
/// </summary>
public sealed class DatabaseApi(bool startsNotificationTimer = false) : IDisposable
{
    private const string MISSING_ORIGINS_REASON =
        $"{TestDatabase.ENV_FILE_NAME} must give {CorsSettings.ORIGINS_KEY} a value; the API does not start without it.";

    private readonly ApiHost host = CreateHost(startsNotificationTimer);
    private TestDatabase? database;
    private HttpClient? client;

    public FakeTimeProvider Clock => host.Clock;

    public RecordingNotificationTimer Timer => host.Timer;

    public FakePushMessageSender PushSender => host.PushSender;

    public RecordingLoggerProvider Logs => host.Logs;

    public Tests.Api.Notion.FakeNotionServer Notion => host.Notion;

    public Tests.Api.GoogleDrive.FakeGoogleServer Google => host.Google;

    public Tests.Api.Spotify.FakeSpotifyServer Spotify => host.Spotify;

    /// <summary>Configuration values that win over .env.test. Set them before the first call.</summary>
    public Dictionary<string, string?> Settings => host.Settings;

    /// <summary>A client logged in as the migrated owner User, who owns the rows of a migrated database.</summary>
    public HttpClient Client => client ??= CreateClient(OwnerUser.ID);

    /// <summary>A client logged in as another User. The caller disposes it.</summary>
    public HttpClient ClientOf(Guid userId) => CreateClient(userId);

    /// <summary>A client that sends no session token. The caller disposes it.</summary>
    public HttpClient AnonymousClient() => CreateClient(null);

    /// <summary>A client that sends this session token. The caller disposes it.</summary>
    public HttpClient ClientWithToken(string token)
    {
        var tokenClient = CreateClient(null);
        tokenClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        return tokenClient;
    }

    public string TokenFor(Guid userId, string? picture = null) => host.TokenFor(userId, picture);

    /// <summary>The API's own Quartz.NET timer. Only started when this host was created with startsNotificationTimer.</summary>
    public QuartzNotificationTimer NotificationTimer => StartedServices().GetRequiredService<QuartzNotificationTimer>();

    private TestDatabase Database => database ??= Recreate();

    /// <summary>Changes the stored state through a context of its own.</summary>
    public void Arrange(Action<FuXiDbContext> arrange)
    {
        using var context = Database.CreateContext();
        arrange(context);
    }

    /// <summary>Changes the stored state and hands back what the test needs from it.</summary>
    public T Arrange<T>(Func<FuXiDbContext, T> arrange)
    {
        using var context = Database.CreateContext();

        return arrange(context);
    }

    /// <summary>Changes the stored state as another User: the rows it adds belong to that User.</summary>
    public T ArrangeAs<T>(Guid userId, Func<FuXiDbContext, T> arrange)
    {
        using var context = Database.CreateContext(userId);

        return arrange(context);
    }

    /// <summary>Changes the stored state as another User.</summary>
    public void ArrangeAs(Guid userId, Action<FuXiDbContext> arrange) => ArrangeAs(userId, context =>
    {
        arrange(context);

        return 0;
    });

    /// <summary>Adds another User with the 6 default settings, the way the first login does. Returns its id.</summary>
    public Guid AddUser(string email = "other@fuxi.test")
    {
        var user = new User { Name = "Other", Email = email, CreatedDate = TestData.Now };
        Arrange(context =>
        {
            context.Users.Add(user);
            context.SaveChanges();
        });
        ArrangeAs(user.Id, context =>
        {
            context.Configs.AddRange(ConfigDefaults.Create());
            context.SaveChanges();
        });

        return user.Id;
    }

    /// <summary>Reads the stored state through a new context, so nothing comes from a change tracker.</summary>
    public T Read<T>(Func<FuXiDbContext, T> read) => Arrange(read);

    /// <summary>Calls the internal function the way Phase 4's timed task will.</summary>
    public async Task<IReadOnlyList<NotificationWord>> GetNotificationWordsAsync(DateTimeOffset date)
    {
        using var scope = StartedServices().CreateScope();
        scope.ServiceProvider.GetRequiredService<CurrentUser>().Id = OwnerUser.ID;
        var wordService = scope.ServiceProvider.GetRequiredService<WordService>();

        return await wordService.GetNotificationWordsAsync(date, TestContext.Current.CancellationToken);
    }

    /// <summary>Runs the timed task's work once, the way a Quartz.NET firing does.</summary>
    public Task SendDueWordsAsync() => SendDueWordsWithTokenAsync(TestContext.Current.CancellationToken);

    /// <summary>Runs the timed task's work once with the given token, as Quartz.NET passes one that a shutdown cancels.</summary>
    public async Task SendDueWordsWithTokenAsync(CancellationToken cancellationToken)
    {
        await using var scope = StartedServices().CreateAsyncScope();
        var notificationService = scope.ServiceProvider.GetRequiredService<NotificationService>();

        await notificationService.SendDueWordsAsync(cancellationToken);
    }

    public void Dispose()
    {
        client?.Dispose();
        host.Dispose();
        database?.Dispose();
    }

    // The session secret is set here, so a test can still set it empty.
    private static ApiHost CreateHost(bool startsNotificationTimer)
    {
        var created = new ApiHost(startsNotificationTimer: startsNotificationTimer);
        created.Settings[AuthSettings.JWT_SECRET_KEY] = ApiHost.TEST_JWT_SECRET;

        return created;
    }

    private static TestDatabase Recreate()
    {
        var created = new TestDatabase();
        try
        {
            created.RecreateMigrated().Dispose();
        }
        catch
        {
            created.Dispose();
            throw;
        }

        return created;
    }

    // The origins are never guessed: a test database setup without them is a setup mistake.
    private static void RequireCorsOrigins()
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();

        Assert.False(string.IsNullOrWhiteSpace(configuration[CorsSettings.ORIGINS_KEY]), MISSING_ORIGINS_REASON);
    }

    private HttpClient CreateClient(Guid? userId)
    {
        StartedServices();

        return host.CreateApiClient(userId);
    }

    private IServiceProvider StartedServices()
    {
        _ = Database;
        RequireCorsOrigins();

        return host.Services;
    }
}
