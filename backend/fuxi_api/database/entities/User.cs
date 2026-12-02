namespace FuXi.Api.Database.Entities;

/// <summary>A person who logged in with Google.</summary>
public class User
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string Email { get; set; }

    public DateTimeOffset CreatedDate { get; set; }
}
