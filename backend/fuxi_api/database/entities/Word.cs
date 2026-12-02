namespace FuXi.Api.Database.Entities;

/// <summary>A word with its translation. Every User who studies it shares this row.</summary>
public class Word
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string Translation { get; set; }
}
