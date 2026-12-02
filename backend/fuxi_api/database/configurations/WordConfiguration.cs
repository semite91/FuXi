using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FuXi.Api.Database.Configurations;

/// <summary>Maps <see cref="Word"/> to the Words table.</summary>
public sealed class WordConfiguration : IEntityTypeConfiguration<Word>
{
    public const string TABLE_NAME = "Words";

    public void Configure(EntityTypeBuilder<Word> builder)
    {
        builder.ToTable(TABLE_NAME);
        builder.Property(word => word.Id).HasDefaultValueSql(ColumnDefaults.UUID_DEFAULT_SQL);
        builder.Property(word => word.Name).IsRequired();
        builder.Property(word => word.Translation).IsRequired();
        // Not unique: a database that already holds the same word twice must still migrate, and nothing is deleted.
        builder.HasIndex(word => new { word.Name, word.Translation });
    }
}
