using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FuXi.Api.Database.Configurations;

/// <summary>Maps <see cref="Config"/> to the Config table. Each User gets the <see cref="ConfigDefaults"/> at the first login.</summary>
public sealed class ConfigConfiguration : IEntityTypeConfiguration<Config>
{
    public const string TABLE_NAME = "Config";
    private const string TEXT_COLUMN_TYPE = "text";

    public void Configure(EntityTypeBuilder<Config> builder)
    {
        builder.ToTable(TABLE_NAME);
        builder.Property(config => config.Id).HasDefaultValueSql(ColumnDefaults.UUID_DEFAULT_SQL);
        builder.Property(config => config.InputType).HasConversion<string>().HasColumnType(TEXT_COLUMN_TYPE);
        builder.HasIndex(config => new { config.UserId, config.Code }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(config => config.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
    }
}
