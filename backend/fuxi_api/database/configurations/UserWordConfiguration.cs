using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FuXi.Api.Database.Configurations;

/// <summary>Maps <see cref="UserWord"/> to the UserWords table.</summary>
public sealed class UserWordConfiguration : IEntityTypeConfiguration<UserWord>
{
    public const string TABLE_NAME = "UserWords";
    private const bool DEFAULT_FLAG = false;
    private const int DEFAULT_COUNT = 0;

    public void Configure(EntityTypeBuilder<UserWord> builder)
    {
        builder.ToTable(TABLE_NAME);
        builder.Property(userWord => userWord.Id).HasDefaultValueSql(ColumnDefaults.UUID_DEFAULT_SQL);
        builder.Property(userWord => userWord.IsKnown).HasDefaultValue(DEFAULT_FLAG);
        builder.Property(userWord => userWord.IsReinforcement).HasDefaultValue(DEFAULT_FLAG);
        builder.Property(userWord => userWord.ShownCount).HasDefaultValue(DEFAULT_COUNT);
        builder.Property(userWord => userWord.KnownCount).HasDefaultValue(DEFAULT_COUNT);
        builder.HasIndex(userWord => new { userWord.UserId, userWord.WordId }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(userWord => userWord.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Word>().WithMany().HasForeignKey(userWord => userWord.WordId).IsRequired().OnDelete(DeleteBehavior.Cascade);
    }
}
