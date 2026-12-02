using FuXi.Api.Database;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FuXi.Api.Auth;

/// <summary>Registers the session token check: every endpoint needs a valid token unless it says AllowAnonymous.</summary>
public static class AuthRegistration
{
    private const string USER_NOT_FOUND = "The User of the token no longer exists.";

    public static IServiceCollection AddFuXiAuth(this IServiceCollection services)
    {
        services.AddScoped<CurrentUser>().AddScoped<AuthService>().AddSingleton<SessionKey>().AddSingleton<SessionToken>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddAuthorizationBuilder().SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SessionKey, TimeProvider>(Configure);

        return services;
    }

    // The key is made when the first token is checked, so it comes from the final configuration.
    private static void Configure(JwtBearerOptions options, SessionKey sessionKey, TimeProvider timeProvider)
    {
        // The claim names stay as the token has them (sub, picture).
        options.MapInboundClaims = false;
        options.TokenHandlers.Clear();
        options.TokenHandlers.Add(new JsonWebTokenHandler());
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = SessionToken.ISSUER,
            ValidAudience = SessionToken.AUDIENCE,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            IssuerSigningKey = sessionKey.Key,
            ClockSkew = TimeSpan.Zero,
            LifetimeValidator = (notBefore, expires, _, _) => IsCurrent(notBefore, expires, timeProvider.GetUtcNow().UtcDateTime),
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = SetCurrentUserAsync };
    }

    // The check uses the app's TimeProvider, so a test clock decides when a token expires.
    private static bool IsCurrent(DateTime? notBefore, DateTime? expires, DateTime now) =>
        expires is not null && expires > now && (notBefore is null || notBefore <= now);

    // A token of a User that was deleted is refused; any other sets the User of this request.
    private static async Task SetCurrentUserAsync(TokenValidatedContext context)
    {
        var subject = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var services = context.HttpContext.RequestServices;
        if (!Guid.TryParse(subject, out var userId)
            || !await services.GetRequiredService<FuXiDbContext>().Users.AnyAsync(user => user.Id == userId, context.HttpContext.RequestAborted))
        {
            context.Fail(USER_NOT_FOUND);
            return;
        }

        services.GetRequiredService<CurrentUser>().Id = userId;
    }
}
