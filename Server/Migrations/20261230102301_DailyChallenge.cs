using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Migrations
{
    /// <inheritdoc />
    public partial class DailyChallenge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "Day",
                table: "Runs",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Goal",
                table: "Runs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Medals",
                table: "Runs",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Days",
                columns: table => new
                {
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    ChallengeId = table.Column<string>(type: "text", nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: false),
                    Marks = table.Column<int[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Days", x => x.Date);
                    table.CheckConstraint("CK_Days_Marks", "cardinality(\"Marks\") = 3 AND \"Marks\"[1] > 0 AND \"Marks\"[2] > \"Marks\"[1] AND \"Marks\"[3] > \"Marks\"[2]");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Runs_Day",
                table: "Runs",
                column: "Day");

            migrationBuilder.AddForeignKey(
                name: "FK_Runs_Days_Day",
                table: "Runs",
                column: "Day",
                principalTable: "Days",
                principalColumn: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Runs_Days_Day",
                table: "Runs");

            migrationBuilder.DropTable(
                name: "Days");

            migrationBuilder.DropIndex(
                name: "IX_Runs_Day",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "Day",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "Goal",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "Medals",
                table: "Runs");
        }
    }
}
