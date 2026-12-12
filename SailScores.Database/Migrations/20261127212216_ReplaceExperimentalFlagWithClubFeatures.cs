using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailScores.Database.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceExperimentalFlagWithClubFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UseExperimentalFeatures",
                table: "Clubs");

            migrationBuilder.AddColumn<string>(
                name: "Features",
                table: "Clubs",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Features",
                table: "Clubs");

            migrationBuilder.AddColumn<bool>(
                name: "UseExperimentalFeatures",
                table: "Clubs",
                type: "bit",
                nullable: true);
        }
    }
}
