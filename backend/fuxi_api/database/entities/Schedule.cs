namespace FuXi.Api.Database.Entities;

/// <summary>A notification window.</summary>
public class Schedule : IUserOwned
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset StartDate { get; set; }

    public DateTimeOffset EndDate { get; set; }
}
