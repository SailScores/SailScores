using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailScores.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddScoreStatsIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Scores_CompetitorId_Stats",
                table: "Scores",
                column: "CompetitorId")
                .Annotation("SqlServer:Include", new[] { "RaceId", "Place", "Code", "RaceSetPlace" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Scores_CompetitorId_Stats",
                table: "Scores");
        }
    }
}
