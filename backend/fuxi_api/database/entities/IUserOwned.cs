namespace FuXi.Api.Database.Entities;

/// <summary>A row that belongs to one User. The database context filters it by the current User and stamps the UserId on add.</summary>
public interface IUserOwned
{
    Guid UserId { get; set; }
}
