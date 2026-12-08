using Microsoft.EntityFrameworkCore;

namespace FuXi.Api.Database;

/// <summary>
/// Fills the shared Words table from database/seed/words.json and gives every User a UserWord for each Word.
/// Both steps add only what is missing, so running it at every startup is safe.
/// </summary>
public static class WordSeed
{
    public const string RESOURCE_NAME = "FuXi.Api.words.json";

    // A seeded Word whose Id, or whose Name and Translation, is already there is skipped (ON CONFLICT DO NOTHING).
    public static void Apply(FuXiDbContext context)
    {
        var words = ReadSeed();
        context.Database.ExecuteSql($"""
            INSERT INTO "Words" ("Id", "Name", "Translation")
            SELECT seed."id", seed."name", seed."translation"
            FROM jsonb_to_recordset({words}::jsonb) AS seed("id" uuid, "name" text, "translation" text)
            ON CONFLICT DO NOTHING
            """);

        // A User created while the Words table was empty would otherwise never get these Words.
        context.Database.ExecuteSql($"""
            INSERT INTO "UserWords" ("UserId", "WordId")
            SELECT person."Id", word."Id" FROM "Users" person CROSS JOIN "Words" word
            WHERE NOT EXISTS (
                SELECT 1 FROM "UserWords" owned WHERE owned."UserId" = person."Id" AND owned."WordId" = word."Id")
            """);
    }

    private static string ReadSeed()
    {
        using var stream = typeof(WordSeed).Assembly.GetManifestResourceStream(RESOURCE_NAME)
            ?? throw new InvalidOperationException($"The embedded resource {RESOURCE_NAME} is missing.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
