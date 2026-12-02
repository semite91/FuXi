using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FuXi.Api.Database.Configurations;

/// <summary>Maps <see cref="User"/> to the Users table.</summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public const string TABLE_NAME = "Users";

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable(TABLE_NAME);
        builder.Property(user => user.Id).HasDefaultValueSql(ColumnDefaults.UUID_DEFAULT_SQL);
        builder.HasIndex(user => user.Email).IsUnique();
    }
}
