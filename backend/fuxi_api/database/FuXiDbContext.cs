using FuXi.Api.Auth;
using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Database;

/// <summary>
/// The FuXi PostgreSQL database. Every <see cref="IUserOwned"/> row is filtered by the current User, and the UserId is
/// stamped when a row is added; with no current User such a context sees no row and cannot add one.
/// </summary>
public sealed class FuXiDbContext(DbContextOptions<FuXiDbContext> options, CurrentUser? currentUser = null) : DbContext(options)
{
    private const string NO_CURRENT_USER = "A row of a User cannot be saved without a current User.";

    public DbSet<User> Users => Set<User>();

    public DbSet<Word> Words => Set<Word>();

    public DbSet<UserWord> UserWords => Set<UserWord>();

    public DbSet<RotatedWord> RotatedWords => Set<RotatedWord>();

    public DbSet<Config> Configs => Set<Config>();

    public DbSet<WordHistory> WordHistories => Set<WordHistory>();

    public DbSet<Schedule> Schedules => Set<Schedule>();

    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    public DbSet<Setting> Settings => Set<Setting>();

    // Read by the query filters; EF turns it into a parameter for each context.
    private Guid? CurrentUserId => currentUser?.Id;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampUserId();

        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampUserId();

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FuXiDbContext).Assembly);
        FilterByUser<UserWord>(modelBuilder);
        FilterByUser<RotatedWord>(modelBuilder);
        FilterByUser<Schedule>(modelBuilder);
        FilterByUser<PushSubscription>(modelBuilder);
        FilterByUser<Setting>(modelBuilder);
        FilterByUser<Config>(modelBuilder);
    }

    // Every DateTimeOffset is saved in UTC so a non-zero offset keeps the same instant.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();

    private void FilterByUser<TEntity>(ModelBuilder modelBuilder) where TEntity : class, IUserOwned =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(row => row.UserId == CurrentUserId);

    // A row added without a UserId (Guid.Empty) belongs to the current User.
    private void StampUserId()
    {
        foreach (var entry in ChangeTracker.Entries<IUserOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.UserId == Guid.Empty)
            {
                entry.Entity.UserId = CurrentUserId ?? throw new InvalidOperationException(NO_CURRENT_USER);
            }
        }
    }
}
