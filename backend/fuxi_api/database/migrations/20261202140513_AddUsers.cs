using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FuXi.Api.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RotatedWords_Words_WordId",
                table: "RotatedWords");

            migrationBuilder.DropForeignKey(
                name: "FK_WordHistory_Words_WordId",
                table: "WordHistory");

            migrationBuilder.DropIndex(
                name: "IX_Settings_Code",
                table: "Settings");

            migrationBuilder.DropIndex(
                name: "IX_Config_Code",
                table: "Config");

            migrationBuilder.RenameColumn(
                name: "WordId",
                table: "WordHistory",
                newName: "UserWordId");

            migrationBuilder.RenameIndex(
                name: "IX_WordHistory_WordId",
                table: "WordHistory",
                newName: "IX_WordHistory_UserWordId");

            migrationBuilder.RenameColumn(
                name: "WordId",
                table: "RotatedWords",
                newName: "UserWordId");

            migrationBuilder.RenameIndex(
                name: "IX_RotatedWords_WordId",
                table: "RotatedWords",
                newName: "IX_RotatedWords_UserWordId");

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Settings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Schedule",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "RotatedWords",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "PushSubscription",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "Config",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserWords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    WordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: true),
                    IsKnown = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsReinforcement = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ShownCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    KnownCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserWords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserWords_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserWords_Words_WordId",
                        column: x => x.WordId,
                        principalTable: "Words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Nothing is deleted: the owner gets the old rows. A UserWord keeps the Id of its old Word, so the
            // RotatedWords and WordHistory rows already point to it.
            migrationBuilder.Sql("""
INSERT INTO "Users" ("Id", "Name", "Email", "CreatedDate")
VALUES ('6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01', 'Sami Habip', 'gheorghehagi91@gmail.com', now())
""");

            migrationBuilder.Sql("""
INSERT INTO "UserWords" ("Id", "UserId", "WordId", "Content", "IsKnown", "IsReinforcement", "ShownCount", "KnownCount")
SELECT "Id", '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01', "Id", "Content", "IsKnown", "IsReinforcement", "ShownCount", "KnownCount" FROM "Words"
""");

            migrationBuilder.Sql("""
UPDATE "Settings" SET "UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
UPDATE "Schedule" SET "UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
UPDATE "RotatedWords" SET "UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
UPDATE "PushSubscription" SET "UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
UPDATE "Config" SET "UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.DropColumn(
                name: "Content",
                table: "Words");

            migrationBuilder.DropColumn(
                name: "IsKnown",
                table: "Words");

            migrationBuilder.DropColumn(
                name: "IsReinforcement",
                table: "Words");

            migrationBuilder.DropColumn(
                name: "KnownCount",
                table: "Words");

            migrationBuilder.DropColumn(
                name: "ShownCount",
                table: "Words");

            migrationBuilder.CreateIndex(
                name: "IX_Words_Name_Translation",
                table: "Words",
                columns: new[] { "Name", "Translation" });

            migrationBuilder.CreateIndex(
                name: "IX_Settings_UserId_Code",
                table: "Settings",
                columns: new[] { "UserId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Config_UserId_Code",
                table: "Config",
                columns: new[] { "UserId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Schedule_UserId",
                table: "Schedule",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_RotatedWords_UserId",
                table: "RotatedWords",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscription_UserId",
                table: "PushSubscription",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserWords_UserId_WordId",
                table: "UserWords",
                columns: new[] { "UserId", "WordId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserWords_WordId",
                table: "UserWords",
                column: "WordId");

            migrationBuilder.AddForeignKey(
                name: "FK_Settings_Users_UserId",
                table: "Settings",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Schedule_Users_UserId",
                table: "Schedule",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RotatedWords_Users_UserId",
                table: "RotatedWords",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PushSubscription_Users_UserId",
                table: "PushSubscription",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Config_Users_UserId",
                table: "Config",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RotatedWords_UserWords_UserWordId",
                table: "RotatedWords",
                column: "UserWordId",
                principalTable: "UserWords",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_WordHistory_UserWords_UserWordId",
                table: "WordHistory",
                column: "UserWordId",
                principalTable: "UserWords",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Settings_Users_UserId",
                table: "Settings");

            migrationBuilder.DropForeignKey(
                name: "FK_Schedule_Users_UserId",
                table: "Schedule");

            migrationBuilder.DropForeignKey(
                name: "FK_RotatedWords_Users_UserId",
                table: "RotatedWords");

            migrationBuilder.DropForeignKey(
                name: "FK_PushSubscription_Users_UserId",
                table: "PushSubscription");

            migrationBuilder.DropForeignKey(
                name: "FK_Config_Users_UserId",
                table: "Config");

            migrationBuilder.DropForeignKey(
                name: "FK_RotatedWords_UserWords_UserWordId",
                table: "RotatedWords");

            migrationBuilder.DropForeignKey(
                name: "FK_WordHistory_UserWords_UserWordId",
                table: "WordHistory");

            // The old layout has one User: the rows of every other User are dropped, the owner's stay.
            migrationBuilder.Sql("""
DELETE FROM "WordHistory" WHERE "UserWordId" IN (SELECT "Id" FROM "UserWords" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01')
""");

            migrationBuilder.Sql("""
DELETE FROM "RotatedWords" WHERE "UserWordId" IN (SELECT "Id" FROM "UserWords" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01')
""");

            migrationBuilder.Sql("""
DELETE FROM "Settings" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
DELETE FROM "Schedule" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
DELETE FROM "RotatedWords" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
DELETE FROM "PushSubscription" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
DELETE FROM "Config" WHERE "UserId" <> '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.AddColumn<string>(
                name: "Content",
                table: "Words",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsKnown",
                table: "Words",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsReinforcement",
                table: "Words",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "KnownCount",
                table: "Words",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ShownCount",
                table: "Words",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
UPDATE "Words" SET "Content" = u."Content", "IsKnown" = u."IsKnown", "IsReinforcement" = u."IsReinforcement",
    "KnownCount" = u."KnownCount", "ShownCount" = u."ShownCount"
FROM "UserWords" u WHERE u."WordId" = "Words"."Id" AND u."UserId" = '6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5f01'
""");

            migrationBuilder.Sql("""
UPDATE "RotatedWords" r SET "UserWordId" = u."WordId" FROM "UserWords" u WHERE u."Id" = r."UserWordId"
""");

            migrationBuilder.Sql("""
UPDATE "WordHistory" h SET "UserWordId" = u."WordId" FROM "UserWords" u WHERE u."Id" = h."UserWordId"
""");

            migrationBuilder.DropTable(
                name: "UserWords");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Words_Name_Translation",
                table: "Words");

            migrationBuilder.DropIndex(
                name: "IX_Settings_UserId_Code",
                table: "Settings");

            migrationBuilder.DropIndex(
                name: "IX_Config_UserId_Code",
                table: "Config");

            migrationBuilder.DropIndex(
                name: "IX_Schedule_UserId",
                table: "Schedule");

            migrationBuilder.DropIndex(
                name: "IX_RotatedWords_UserId",
                table: "RotatedWords");

            migrationBuilder.DropIndex(
                name: "IX_PushSubscription_UserId",
                table: "PushSubscription");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Schedule");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "RotatedWords");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "PushSubscription");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Config");

            migrationBuilder.RenameColumn(
                name: "UserWordId",
                table: "WordHistory",
                newName: "WordId");

            migrationBuilder.RenameIndex(
                name: "IX_WordHistory_UserWordId",
                table: "WordHistory",
                newName: "IX_WordHistory_WordId");

            migrationBuilder.RenameColumn(
                name: "UserWordId",
                table: "RotatedWords",
                newName: "WordId");

            migrationBuilder.RenameIndex(
                name: "IX_RotatedWords_UserWordId",
                table: "RotatedWords",
                newName: "IX_RotatedWords_WordId");

            migrationBuilder.CreateIndex(
                name: "IX_Settings_Code",
                table: "Settings",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Config_Code",
                table: "Config",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_RotatedWords_Words_WordId",
                table: "RotatedWords",
                column: "WordId",
                principalTable: "Words",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_WordHistory_Words_WordId",
                table: "WordHistory",
                column: "WordId",
                principalTable: "Words",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
