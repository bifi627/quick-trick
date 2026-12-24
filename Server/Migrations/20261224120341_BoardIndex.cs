using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Migrations
{
    /// <inheritdoc />
    public partial class BoardIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // By hand, not in ServerDb: EF Core 10 cannot index a column of a complex property (Score); version 11 can.
            // It holds all the board query reads, so that Postgres need not touch the rows with their replays.
            migrationBuilder.Sql("""CREATE INDEX "IX_Runs_Board" ON "Runs" ("Board", "PlayerId", "Score" DESC, "ReceivedAt", "Id") WHERE "Ranked";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX "IX_Runs_Board";""");
        }
    }
}
