namespace FuXi.Api.Auth;

/// <summary>The User of the current request, or of the run the notification task makes for one User. Null means nobody.</summary>
public sealed class CurrentUser
{
    public Guid? Id { get; set; }
}
