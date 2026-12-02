using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FuXi.Api.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddDefaultNotificationWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Config",
                columns: new[] { "Id", "Code", "InputType", "Name", "Value" },
                values: new object[,]
                {
                    { new Guid("6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5e05"), "NotificationStartTime", "Time", "Default notification start time", "09:00" },
                    { new Guid("6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5e06"), "NotificationEndTime", "Time", "Default notification end time", "22:00" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Config",
                keyColumn: "Id",
                keyValues: new object[]
                {
                    new Guid("6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5e05"),
                    new Guid("6f1c2a3e-0b7d-4c5a-9e21-1a2b3c4d5e06")
                });
        }
    }
}
