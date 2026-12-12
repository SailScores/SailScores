using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailScores.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddRaceSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RaceSetId",
                table: "Races",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StartName",
                table: "Races",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StartRank",
                table: "Races",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RaceSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClubId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Settings = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    UpdatedDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RaceSets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RaceSets_Series_SeriesId",
                        column: x => x.SeriesId,
                        principalTable: "Series",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Races_RaceSetId",
                table: "Races",
                column: "RaceSetId");

            migrationBuilder.CreateIndex(
                name: "IX_RaceSets_SeriesId",
                table: "RaceSets",
                column: "SeriesId");

            migrationBuilder.AddForeignKey(
                name: "FK_Races_RaceSets_RaceSetId",
                table: "Races",
                column: "RaceSetId",
                principalTable: "RaceSets",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Races_RaceSets_RaceSetId",
                table: "Races");

            migrationBuilder.DropTable(
                name: "RaceSets");

            migrationBuilder.DropIndex(
                name: "IX_Races_RaceSetId",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "RaceSetId",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "StartName",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "StartRank",
                table: "Races");
        }
    }
}
