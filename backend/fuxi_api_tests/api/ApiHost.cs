using System.Net.Http.Headers;
using FuXi.Api.Auth;
using FuXi.Api.Database.Entities;
using FuXi.Api.GoogleDrive;
using FuXi.Api.Notion;
using FuXi.Api.Push;
using FuXi.Api.Spotify;
using FuXi.Api.Tests.Api.Spotify;
using FuXi.Api.Tests.Api.GoogleDrive;
using FuXi.Api.Tests.Api.Notion;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace FuXi.Api.Tests.Api;

/// <summary>
/// Runs the API in memory with a fake clock and a recording notification timer.
/// No push service is ever called: every push goes to <see cref="PushSender"/>.
/// The Quartz.NET timer is not started unless <paramref name="startsNotificationTimer"/> is true.
/// The environment the API reads at startup is prepared by <see cref="NowApi"/> or <see cref="DatabaseApi"/>.
/// </summary>
public sealed class ApiHost(bool replacesServices = true, bool startsNotificationTimer = false, bool skipsUserLookup = false) : WebApplicationFactory<Program>
{
    /// <summary>The User a host without a database logs in: <paramref name="skipsUserLookup"/> accepts any valid token as this User.</summary>
    public static readonly Guid NO_DATABASE_USER_ID = Guid.Parse("00000000-0000-0000-0000-00000000f001");

    public const string BASE_ADDRESS = "https://localhost";
    public const string TEST_JWT_SECRET = "a-test-secret-of-more-than-32-characters";
    private const string BEARER_SCHEME = "Bearer";

    public FakeTimeProvider Clock { get; } = new(TestData.Now);

    public RecordingNotificationTimer Timer { get; } = new();

    public FakePushMessageSender PushSender { get; } = new();

    public RecordingLoggerProvider Logs { get; } = new();

    /// <summary>Answers every call the API makes to Notion; nothing reaches api.notion.com.</summary>
    public FakeNotionServer Notion { get; } = new();

    /// <summary>Answers every call the API makes to Google; nothing reaches Google.</summary>
    public FakeGoogleServer Google { get; } = new();

    /// <summary>Answers every call the API makes to Spotify; nothing reaches Spotify.</summary>
    public FakeSpotifyServer Spotify { get; } = new();

    /// <summary>Configuration values that win over the env file. Set them before the host starts.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    /// <summary>
    /// A client that calls over HTTPS and never follows a redirect on its own. With a user id it sends that User's session
    /// token, made with the fake clock; without one it sends no token.
    /// </summary>
    public HttpClient CreateApiClient(Guid? userId = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(BASE_ADDRESS), AllowAutoRedirect = false });
        if (userId is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(BEARER_SCHEME, TokenFor(userId.Value));
        }

        return client;
    }

    /// <summary>The session token of a User, signed with the test secret and the fake clock.</summary>
    public string TokenFor(Guid userId, string? picture = null)
    {
        var user = new User { Id = userId, Name = "test", Email = "test@fuxi.test" };

        return Services.GetRequiredService<SessionToken>().Create(user, picture) ?? throw new InvalidOperationException("The host has no JWT secret.");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(Settings));
        builder.ConfigureTestServices(ReplacePushServices);
        if (skipsUserLookup)
        {
            builder.ConfigureTestServices(SkipUserLookup);
        }

        if (replacesServices)
        {
            builder.ConfigureTestServices(ReplaceClockAndTimer);
        }
    }

    // A host without a database cannot look the User up; the signature and the lifetime of the token are still checked.
    private static void SkipUserLookup(IServiceCollection services) =>
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    context.HttpContext.RequestServices.GetRequiredService<CurrentUser>().Id = NO_DATABASE_USER_ID;
                    return Task.CompletedTask;
                },
            });

    private void ReplacePushServices(IServiceCollection services)
    {
        services.AddSingleton<ILoggerProvider>(Logs);
        services.RemoveAll<IPushMessageSender>();
        services.AddSingleton<IPushMessageSender>(PushSender);
        services.AddHttpClient(NotionOAuthClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Notion);
        services.AddHttpClient(GoogleOAuthClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Google);
        services.AddHttpClient(SpotifyOAuthClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Spotify);
        if (!startsNotificationTimer)
        {
            SkipNotificationTimerStart(services);
        }
    }

    private void ReplaceClockAndTimer(IServiceCollection services)
    {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(Clock);
        if (!startsNotificationTimer)
        {
            services.RemoveAll<INotificationTimer>();
            services.AddSingleton<INotificationTimer>(Timer);
        }
    }

    // The timer's hosted service is registered through a factory, so the factory's result tells which one it is.
    private static void SkipNotificationTimerStart(IServiceCollection services)
    {
        for (var index = 0; index < services.Count; index++)
        {
            var descriptor = services[index];
            if (descriptor.ServiceType != typeof(IHostedService) || descriptor.IsKeyedService || descriptor.ImplementationFactory is null)
            {
                continue;
            }

            var factory = descriptor.ImplementationFactory;
            services[index] = ServiceDescriptor.Singleton<IHostedService>(provider =>
                factory(provider) is var service && service is QuartzNotificationTimer ? new SkippedHostedService() : (IHostedService)service);
        }
    }
}
