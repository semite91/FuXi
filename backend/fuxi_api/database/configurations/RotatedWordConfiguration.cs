using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FuXi.Api.Database.Configurations;

/// <summary>Maps <see cref="RotatedWord"/> to the RotatedWords table.</summary>
public sealed class RotatedWordConfiguration : IEntityTypeConfiguration<RotatedWord>
{
    public const string TABLE_NAME = "RotatedWords";
    private const int DEFAULT_COUNTER = 1;

    public void Configure(EntityTypeBuilder<RotatedWord> builder)
    {
        builder.ToTable(TABLE_NAME);
        builder.Property(rotatedWord => rotatedWord.Id).HasDefaultValueSql(ColumnDefaults.UUID_DEFAULT_SQL);
        builder.Property(rotatedWord => rotatedWord.Counter).HasDefaultValue(DEFAULT_COUNTER);
        builder.HasOne<User>().WithMany().HasForeignKey(rotatedWord => rotatedWord.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(rotatedWord => rotatedWord.UserWordId).IsUnique();
        builder.HasOne<UserWord>()
            .WithMany()
            .HasForeignKey(rotatedWord => rotatedWord.UserWordId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}
