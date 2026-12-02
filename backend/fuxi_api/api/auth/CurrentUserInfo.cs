namespace FuXi.Api.Auth;

/// <summary>
/// The logged-in User as the app shows it. The picture is the address Google gave at the login. The RAG engine builds
/// one index from the sources of the first User, so UsesOwnSources is false for every other User.
/// </summary>
public sealed record CurrentUserInfo(string Name, string Email, string? Picture, bool UsesOwnSources);
