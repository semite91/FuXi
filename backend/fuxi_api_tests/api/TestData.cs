using System.Globalization;
using FuXi.Api.Database;
using FuXi.Api.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Tests.Api;

/// <summary>Builds the stored state the API tests start from.</summary>
public static class TestData
{
    public const string ROTATION_COUNT_CODE = ConfigCodes.ROTATION_COUNT;
    public const string ROTATION_PERIOD_CODE = ConfigCodes.ROTATION_PERIOD;
    public const string REINFORCEMENT_PERIOD_CODE = ConfigCodes.REINFORCEMENT_PERIOD;
    public const string NOTIFICATION_PERIOD_CODE = ConfigCodes.NOTIFICATION_PERIOD;
    public const int SEEDED_CONFIG_COUNT = 6;
    public const int SEEDED_NOTIFICATION_PERIOD = 15;
    public const int SEEDED_ROTATION_COUNT = 20;
    public const int SEEDED_ROTATION_PERIOD = 15;
    public const int SEEDED_REINFORCEMENT_PERIOD = 10800;
    public const int FIRST_COUNTER = 1;
    public const string WORD_NAME = "apple";
    public const string OTHER_WORD_NAME = "banana";
    public const string TRANSLATION = "elma";
    public const string PUSH_P256DH = "p256dh-of-a-test-";
    public const string PUSH_AUTH = "auth-of-a-test-";

    // Months before the real date, so a rule that reads the real clock gives another result.
    private const string NOW_TEXT = "2026-01-15T10:00:00+00:00";
    private const string SCHEDULE_DAY_TEXT = "2026-11-10T00:00:00+00:00";
    private const string ROUND_TRIP_FORMAT = "O";
    private const string NUMBERED_NAME_FORMAT = "{0}{1:D3}";
    private const string DEFAULT_NAME_PREFIX = "word";

    private const string FAILING_FUNCTION_SQL = """
        CREATE OR REPLACE FUNCTION fail_statement() RETURNS trigger AS $$
        BEGIN
            RAISE EXCEPTION 'Failure injected by a test';
        END;
        $$ LANGUAGE plpgsql
        """;
    private const string FAIL_WORD_HISTORY_INSERT_SQL =
        "CREATE TRIGGER fail_word_history_insert BEFORE INSERT ON \"WordHistory\" FOR EACH ROW EXECUTE FUNCTION fail_statement()";
    private const string FAIL_ROTATED_WORD_DELETE_SQL =
        "CREATE TRIGGER fail_rotated_word_delete BEFORE DELETE ON \"RotatedWords\" FOR EACH ROW EXECUTE FUNCTION fail_statement()";

    public static readonly DateTimeOffset Now = ParseDate(NOW_TEXT);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UserWord, string> NAMES = [];

    private static readonly DateTimeOffset ScheduleDay = ParseDate(SCHEDULE_DAY_TEXT);

    /// <summary>A UTC time on the day the Notification Window tests use.</summary>
    public static DateTimeOffset TimeOfDay(int hour, int minute = 0) => ScheduleDay.AddHours(hour).AddMinutes(minute);

    public static DateTimeOffset ParseDate(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    /// <summary>The ISO 8601 text of a date-time, as a query value carries it.</summary>
    public static string Iso(DateTimeOffset date) => date.ToString(ROUND_TRIP_FORMAT, CultureInfo.InvariantCulture);

    /// <summary>Adds the shared Word (or finds it) and the current User's UserWord of it. The UserWord's Id is the id the API shows.</summary>
    public static UserWord AddWord(
        FuXiDbContext context,
        string name = WORD_NAME,
        bool isKnown = false,
        bool isReinforcement = false,
        int shownCount = 0,
        int knownCount = 0,
        string? content = null)
    {
        var word = FindOrAddSharedWord(context, name);
        var userWord = new UserWord
        {
            WordId = word.Id,
            IsKnown = isKnown,
            IsReinforcement = isReinforcement,
            ShownCount = shownCount,
            KnownCount = knownCount,
            Content = content,
        };
        context.UserWords.Add(userWord);
        context.SaveChanges();
        NAMES.Add(userWord, name);

        return userWord;
    }

    // A word two Users both study is one Words row.
    private static Word FindOrAddSharedWord(FuXiDbContext context, string name)
    {
        var word = context.Words.SingleOrDefault(stored => stored.Name == name && stored.Translation == TRANSLATION);
        if (word is null)
        {
            word = new Word { Name = name, Translation = TRANSLATION };
            context.Words.Add(word);
            context.SaveChanges();
        }

        return word;
    }

    /// <summary>The name of the shared Word of a UserWord this class added.</summary>
    public static string NameOf(this UserWord userWord) => NAMES.TryGetValue(userWord, out var name) ? name : throw new InvalidOperationException("The UserWord was not added by TestData.");

    /// <summary>Adds Words named prefix001, prefix002 and so on. Each can be drawn into the Rotation.</summary>
    public static IReadOnlyList<UserWord> AddWords(FuXiDbContext context, int count, string namePrefix = DEFAULT_NAME_PREFIX)
    {
        var words = Enumerable.Range(1, count)
            .Select(number => new Word { Name = NumberedName(namePrefix, number), Translation = TRANSLATION })
            .ToList();
        context.Words.AddRange(words);
        context.SaveChanges();
        var userWords = words.Select(word => new UserWord { WordId = word.Id }).ToList();
        context.UserWords.AddRange(userWords);
        context.SaveChanges();
        for (var index = 0; index < words.Count; index++)
        {
            NAMES.Add(userWords[index], words[index].Name);
        }

        return userWords;
    }

    public static RotatedWord AddRotatedWord(
        FuXiDbContext context, UserWord word, int counter = FIRST_COUNTER, DateTimeOffset? lastShownDate = null)
    {
        var rotatedWord = new RotatedWord { UserWordId = word.Id, Counter = counter, LastShownDate = lastShownDate };
        context.RotatedWords.Add(rotatedWord);
        context.SaveChanges();

        return rotatedWord;
    }

    /// <summary>Adds Words that are all in the Rotation and were never shown.</summary>
    public static IReadOnlyList<UserWord> AddRotatedWords(FuXiDbContext context, int count, string namePrefix = DEFAULT_NAME_PREFIX)
    {
        var words = AddWords(context, count, namePrefix);
        context.RotatedWords.AddRange(words.Select(word => new RotatedWord { UserWordId = word.Id, Counter = FIRST_COUNTER }));
        context.SaveChanges();

        return words;
    }

    public static WordHistory AddHistory(FuXiDbContext context, UserWord word, bool isKnown, DateTimeOffset date)
    {
        var history = new WordHistory { UserWordId = word.Id, IsKnown = isKnown, Date = date };
        context.WordHistories.Add(history);
        context.SaveChanges();

        return history;
    }

    public static Schedule AddSchedule(FuXiDbContext context, DateTimeOffset startDate, DateTimeOffset endDate)
    {
        var schedule = new Schedule { StartDate = startDate, EndDate = endDate };
        context.Schedules.Add(schedule);
        context.SaveChanges();

        return schedule;
    }

    public static PushSubscription AddPushSubscription(FuXiDbContext context, string endpoint)
    {
        var subscription = new PushSubscription
        {
            Endpoint = endpoint,
            P256dh = PUSH_P256DH + endpoint.Length,
            Auth = PUSH_AUTH + endpoint.Length,
            CreatedDate = Now,
        };
        context.PushSubscriptions.Add(subscription);
        context.SaveChanges();

        return subscription;
    }

    public static Config ConfigOf(FuXiDbContext context, string code) =>
        context.Configs.AsNoTracking().Single(config => config.Code == code);

    public static void SetConfig(FuXiDbContext context, string code, int value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        context.Configs.Where(config => config.Code == code)
            .ExecuteUpdate(setters => setters.SetProperty(config => config.Value, text));
    }

    /// <summary>From now on every INSERT into WordHistory fails in the database.</summary>
    public static void FailWordHistoryInsert(FuXiDbContext context)
    {
        context.Database.ExecuteSqlRaw(FAILING_FUNCTION_SQL);
        context.Database.ExecuteSqlRaw(FAIL_WORD_HISTORY_INSERT_SQL);
    }

    /// <summary>From now on every DELETE from RotatedWords fails in the database.</summary>
    public static void FailRotatedWordDelete(FuXiDbContext context)
    {
        context.Database.ExecuteSqlRaw(FAILING_FUNCTION_SQL);
        context.Database.ExecuteSqlRaw(FAIL_ROTATED_WORD_DELETE_SQL);
    }

    private static string NumberedName(string prefix, int number) =>
        string.Format(CultureInfo.InvariantCulture, NUMBERED_NAME_FORMAT, prefix, number);
}
