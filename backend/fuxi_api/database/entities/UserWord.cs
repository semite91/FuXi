namespace FuXi.Api.Database.Entities;

/// <summary>One User's study state of a Word: its content, flags and counters.</summary>
public class UserWord : IUserOwned
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid WordId { get; set; }

    public string? Content { get; set; }

    public bool IsKnown { get; set; }

    public bool IsReinforcement { get; set; }

    public int ShownCount { get; set; }

    public int KnownCount { get; set; }
}
