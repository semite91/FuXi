namespace FuXi.Api.OAuth;

/// <summary>
/// Where the browser goes to start a sign-in. The connect endpoints answer it as JSON instead of a redirect,
/// because a browser navigation cannot carry the session token; the app asks with the token, then navigates.
/// </summary>
public sealed record SignInAddress(string Address);
