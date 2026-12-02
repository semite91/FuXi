namespace FuXi.Api.Database.Entities;

/// <summary>A word that is currently in the rotation.</summary>
public class RotatedWord : IUserOwned
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid UserWordId { get; set; }

    public DateTimeOffset? LastShownDate { get; set; }

    public int Counter { get; set; }
}
