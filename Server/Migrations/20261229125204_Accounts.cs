using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Migrations
{
    /// <inheritdoc />
    public partial class Accounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "Quests",
                table: "Players",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<int>(
                name: "ReplacedById",
                table: "Players",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Players_ReplacedById",
                table: "Players",
                column: "ReplacedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Players_Players_ReplacedById",
                table: "Players",
                column: "ReplacedById",
                principalTable: "Players",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Players_Players_ReplacedById",
                table: "Players");

            migrationBuilder.DropIndex(
                name: "IX_Players_ReplacedById",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "Quests",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "ReplacedById",
                table: "Players");
        }
    }
}
