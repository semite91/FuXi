using System.Security.Claims;
using FuXi.Api.Database;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Auth;

/// <summary>Maps the login endpoints to <see cref="AuthService"/>.</summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet(ApiRoutes.GOOGLE_LOGIN_START, (AuthService service) => TypedResults.Redirect(service.StartLogin())).AllowAnonymous();

        // Google sends the person's browser here with code and state, or with error and state.
        routes.MapGet(ApiRoutes.GOOGLE_LOGIN_CALLBACK, async (string? code, string? state, string? error, AuthService service, CancellationToken cancellationToken) =>
            TypedResults.Redirect(await service.HandleCallbackAsync(code, state, error, cancellationToken))).AllowAnonymous();

        routes.MapGet(ApiRoutes.GET_CURRENT_USER, async (ClaimsPrincipal principal, CurrentUser currentUser, FuXiDbContext database, CancellationToken cancellationToken) =>
        {
            var user = await database.Users.AsNoTracking().SingleAsync(user => user.Id == currentUser.Id, cancellationToken);
            var picture = principal.FindFirstValue(SessionToken.PICTURE_CLAIM);

            // The first User created is the one whose Notion, Google Drive and Spotify the RAG engine reads.
            var firstUserId = await database.Users.AsNoTracking().OrderBy(stored => stored.CreatedDate).ThenBy(stored => stored.Id)
                .Select(stored => stored.Id).FirstAsync(cancellationToken);

            return new CurrentUserInfo(user.Name, user.Email, string.IsNullOrEmpty(picture) ? null : picture, user.Id == firstUserId);
        });

        return routes;
    }
}
