using System.Globalization;
using FluentAssertions;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Xunit;

namespace FuXi.Api.Tests.Database;

/// <summary>Phase 11, sections A and E: the Users and UserWords tables, the owner migration and the per-user rows.</summary>
// Shares the smoke tests' collection: both change process-wide environment variables.
[Collection(nameof(SmokeTests))]
public sealed class UserTablesTests : IDisposable
{
    private const string UNIQUE_VIOLATION = "23505";
    private const string FOREIGN_KEY_VIOLATION = "23503";
    private const string NOT_NULL_VIOLATION = "23502";
    private const string OTHER_EMAIL = "other@fuxi.test";
    private const string WORD_NAME = "apple";
    private const string WORD_TRANSLATION = "elma";
    private const string CONTENT = "a story";
    private const string SEEDED_CODE = "RotationCount";
    private const int SEEDED_CONFIG_COUNT = 6;
    private const int SHOWN_COUNT = 3;
    private const int KNOWN_COUNT = 2;
    private const string COUNT_SQL = "SELECT count(*)::int AS \"Value\" FROM \"{0}\"";
    private const string NOT_OWNER_FILTER = " WHERE \"UserId\" <> '{1}'";
    private const string SQL_DATE = "2026-11-10T08:18:00+00:00";

    private readonly TestDatabase database = new();

    [Fact]
    public void UsersTableHasExpectedColumnsAndUniqueEmail()
    {
        // A1
        using var context = ModelContext();
        var user = context.Model.FindEntityType(typeof(User))!;

        user.GetProperties().Select(property => property.Name).Should().BeEquivalentTo("Id", "Name", "Email", "CreatedDate");
        user.GetProperties().Should().OnlyContain(property => !property.IsNullable);
        user.GetIndexes().Should().ContainSingle(index => index.IsUnique).Which.Properties.Single().Name.Should().Be(nameof(User.Email));
    }

    [Fact]
    public void MigrationKeepsEveryOldRowAndGivesThemToTheOwner()
    {
        // A2, A3, A4, A5, A6
        var wordId = Guid.NewGuid();
        using var context = database.RecreateMigratedTo(ExpectedSchema.ADD_DEFAULT_NOTIFICATION_WINDOW_MIGRATION_SUFFIX);
        ArrangeOldRows(context, wordId);

        context.Database.Migrate();

        using var owner = database.CreateContext();
        owner.Users.Should().ContainSingle().Which.Should().Match<User>(user =>
            user.Id == OwnerUser.ID && user.Name == OwnerUser.NAME && user.Email == OwnerUser.EMAIL);
        owner.Words.Should().ContainSingle().Which.Should().Match<Word>(word => word.Name == WORD_NAME && word.Translation == WORD_TRANSLATION);
        var userWord = owner.UserWords.AsNoTracking().Should().ContainSingle().Subject;
        userWord.Should().Match<UserWord>(stored => stored.WordId == wordId && stored.Content == CONTENT && stored.IsKnown && stored.IsReinforcement
            && stored.ShownCount == SHOWN_COUNT && stored.KnownCount == KNOWN_COUNT);
        owner.RotatedWords.Should().ContainSingle().Which.UserWordId.Should().Be(userWord.Id);
        owner.WordHistories.Should().ContainSingle().Which.UserWordId.Should().Be(userWord.Id);
        owner.Schedules.Should().ContainSingle();
        owner.PushSubscriptions.Should().ContainSingle();
        owner.Configs.Should().HaveCount(SEEDED_CONFIG_COUNT).And.OnlyContain(config => config.UserId == OwnerUser.ID);
        owner.Configs.Single(config => config.Code == SEEDED_CODE).Value.Should().Be("35");
        owner.Settings.Should().ContainSingle();
        AllRowsBelongToOwner(context);
    }

    [Fact]
    public void RollbackKeepsTheOwnersDataInTheOldLayout()
    {
        // A11
        var wordId = Guid.NewGuid();
        using var context = database.RecreateMigratedTo(ExpectedSchema.ADD_DEFAULT_NOTIFICATION_WINDOW_MIGRATION_SUFFIX);
        ArrangeOldRows(context, wordId);
        context.Database.Migrate();

        var previous = context.Database.GetMigrations().Reverse().Skip(1).First();
        context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().Migrate(previous);

        Count(context, "Words").Should().Be(1);
        context.Database.SqlQuery<string>($"SELECT \"Content\" AS \"Value\" FROM \"Words\"").Single().Should().Be(CONTENT);
        context.Database.SqlQuery<int>($"SELECT \"ShownCount\" AS \"Value\" FROM \"Words\"").Single().Should().Be(SHOWN_COUNT);
        context.Database.SqlQuery<Guid>($"SELECT \"WordId\" AS \"Value\" FROM \"RotatedWords\"").Single().Should().Be(wordId);
        context.Database.SqlQuery<Guid>($"SELECT \"WordId\" AS \"Value\" FROM \"WordHistory\"").Single().Should().Be(wordId);
        Count(context, "Config").Should().Be(SEEDED_CONFIG_COUNT);
    }

    [Fact]
    public void SecondUserCanHaveItsOwnConfigWithTheSameCode()
    {
        // A7
        using var context = database.RecreateMigrated();
        var other = AddUser(context, OTHER_EMAIL);
        using var otherContext = database.CreateContext(other.Id);

        otherContext.Configs.AddRange(ConfigDefaults.Create());
        otherContext.SaveChanges();

        otherContext.Configs.Count().Should().Be(SEEDED_CONFIG_COUNT);
        context.Configs.Count().Should().Be(SEEDED_CONFIG_COUNT);
    }

    [Fact]
    public void RowWithoutUserIsNotSaved()
    {
        // A8
        using var withoutUser = database.CreateContextWithoutUser();
        database.RecreateMigrated().Dispose();
        withoutUser.Schedules.Add(new Schedule { StartDate = DateTimeOffset.Parse(SQL_DATE), EndDate = DateTimeOffset.Parse(SQL_DATE).AddHours(1) });

        withoutUser.Invoking(context => context.SaveChanges()).Should().Throw<InvalidOperationException>();
        withoutUser.Schedules.Should().BeEmpty();
    }

    [Fact]
    public void RowOfUnknownUserIsRejected()
    {
        // A8
        using var context = database.RecreateMigrated();
        context.Schedules.Add(new Schedule
        {
            UserId = Guid.NewGuid(),
            StartDate = DateTimeOffset.Parse(SQL_DATE),
            EndDate = DateTimeOffset.Parse(SQL_DATE).AddHours(1),
        });

        context.Invoking(saved => saved.SaveChanges()).Should().Throw<DbUpdateException>()
            .WithInnerException<PostgresException>().Which.SqlState.Should().Be(FOREIGN_KEY_VIOLATION);
    }

    [Fact]
    public void UserIdColumnIsRequired()
    {
        // A8
        using var context = database.RecreateMigrated();

        var insert = () => context.Database.ExecuteSqlRaw("INSERT INTO \"Settings\" (\"Code\", \"Value\", \"UserId\") VALUES ('x', 'y', NULL)");

        insert.Should().Throw<PostgresException>().Which.SqlState.Should().Be(NOT_NULL_VIOLATION);
    }

    [Fact]
    public void DeletingUserDeletesItsRowsAndKeepsSharedWords()
    {
        // A9
        using var context = database.RecreateMigrated();
        var other = AddUser(context, OTHER_EMAIL);
        using var otherContext = database.CreateContext(other.Id);
        var word = new Word { Name = WORD_NAME, Translation = WORD_TRANSLATION };
        otherContext.Words.Add(word);
        otherContext.SaveChanges();
        var userWord = new UserWord { WordId = word.Id };
        otherContext.UserWords.Add(userWord);
        otherContext.Configs.AddRange(ConfigDefaults.Create());
        otherContext.SaveChanges();
        otherContext.RotatedWords.Add(new RotatedWord { UserWordId = userWord.Id });
        otherContext.WordHistories.Add(new WordHistory { UserWordId = userWord.Id, Date = DateTimeOffset.Parse(SQL_DATE) });
        otherContext.SaveChanges();

        context.Users.Where(user => user.Id == other.Id).ExecuteDelete();

        otherContext.ChangeTracker.Clear();
        otherContext.UserWords.Should().BeEmpty();
        otherContext.RotatedWords.Should().BeEmpty();
        otherContext.Configs.Should().BeEmpty();
        Count(context, "WordHistory").Should().Be(0);
        context.Words.Should().ContainSingle();
    }

    [Fact]
    public void SecondUserWordForTheSameUserAndWordIsRejected()
    {
        // A10
        using var context = database.RecreateMigrated();
        var word = new Word { Name = WORD_NAME, Translation = WORD_TRANSLATION };
        context.Words.Add(word);
        context.SaveChanges();
        context.UserWords.Add(new UserWord { WordId = word.Id });
        context.SaveChanges();
        context.UserWords.Add(new UserWord { WordId = word.Id });

        context.Invoking(saved => saved.SaveChanges()).Should().Throw<DbUpdateException>()
            .WithInnerException<PostgresException>().Which.SqlState.Should().Be(UNIQUE_VIOLATION);
    }

    [Fact]
    public void ModelHasNoPendingChange()
    {
        // A12
        using var context = ModelContext();

        context.Database.HasPendingModelChanges().Should().BeFalse();
    }

    [Fact]
    public void TwoUsersStudyTheSameWordWithTheirOwnState()
    {
        // E3
        using var context = database.RecreateMigrated();
        var word = new Word { Name = WORD_NAME, Translation = WORD_TRANSLATION };
        context.Words.Add(word);
        context.SaveChanges();
        context.UserWords.Add(new UserWord { WordId = word.Id, IsKnown = true, Content = CONTENT });
        context.SaveChanges();
        var other = AddUser(context, OTHER_EMAIL);
        using var otherContext = database.CreateContext(other.Id);
        otherContext.UserWords.Add(new UserWord { WordId = word.Id });
        otherContext.SaveChanges();

        context.UserWords.AsNoTracking().Single().Should().Match<UserWord>(stored => stored.IsKnown && stored.Content == CONTENT);
        otherContext.UserWords.AsNoTracking().Single().Should().Match<UserWord>(stored => !stored.IsKnown && stored.Content == null);
    }

    public void Dispose() => database.Dispose();

    private static FuXiDbContext ModelContext() => ModelOnlyContext.Create();

    private static User AddUser(FuXiDbContext context, string email)
    {
        var user = new User { Name = "Other", Email = email, CreatedDate = DateTimeOffset.Parse(SQL_DATE) };
        context.Users.Add(user);
        context.SaveChanges();

        return user;
    }

    private static int Count(FuXiDbContext context, string table) =>
        context.Database.SqlQueryRaw<int>(string.Format(CultureInfo.InvariantCulture, COUNT_SQL, table)).Single();

    // The migration puts every user-owned row under the owner, so no row is left with another user.
    private static void AllRowsBelongToOwner(FuXiDbContext context)
    {
        foreach (var table in new[] { "RotatedWords", "Schedule", "Settings", "Config", "PushSubscription", "UserWords" })
        {
            context.Database.SqlQueryRaw<int>(string.Format(CultureInfo.InvariantCulture, COUNT_SQL + NOT_OWNER_FILTER, table, OwnerUser.ID))
                .Single().Should().Be(0, table);
        }
    }

    // Raw SQL: the database has the layout before Phase 11.
    private static void ArrangeOldRows(FuXiDbContext context, Guid wordId)
    {
        var date = DateTimeOffset.Parse(SQL_DATE);
        context.Database.ExecuteSql(
            $"INSERT INTO \"Words\" (\"Id\", \"Name\", \"Translation\", \"Content\", \"IsKnown\", \"IsReinforcement\", \"ShownCount\", \"KnownCount\") VALUES ({wordId}, {WORD_NAME}, {WORD_TRANSLATION}, {CONTENT}, true, true, {SHOWN_COUNT}, {KNOWN_COUNT})");
        context.Database.ExecuteSql($"INSERT INTO \"RotatedWords\" (\"WordId\", \"LastShownDate\") VALUES ({wordId}, {date})");
        context.Database.ExecuteSql($"INSERT INTO \"WordHistory\" (\"WordId\", \"IsKnown\", \"Date\") VALUES ({wordId}, true, {date})");
        context.Database.ExecuteSql($"INSERT INTO \"Schedule\" (\"StartDate\", \"EndDate\") VALUES ({date}, {date.AddHours(1)})");
        context.Database.ExecuteSql(
            $"INSERT INTO \"PushSubscription\" (\"Endpoint\", \"P256dh\", \"Auth\", \"CreatedDate\") VALUES ('https://push.example.test/e', 'k', 'a', {date})");
        context.Database.ExecuteSql($"INSERT INTO \"Settings\" (\"Code\", \"Value\") VALUES ('NotionAccessToken', 'secret')");
        context.Database.ExecuteSql($"UPDATE \"Config\" SET \"Value\" = '35' WHERE \"Code\" = {SEEDED_CODE}");
    }
}
