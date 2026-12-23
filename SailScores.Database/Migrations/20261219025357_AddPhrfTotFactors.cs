using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailScores.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddPhrfTotFactors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PhrfTotB",
                table: "Races",
                type: "decimal(7,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PhrfTotA",
                table: "HandicapSystems",
                type: "decimal(7,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PhrfTotB",
                table: "HandicapSystems",
                type: "decimal(7,2)",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "HandicapSystems",
                keyColumn: "Id",
                keyValue: new Guid("a1b2c3d4-0001-0000-0000-000000000001"),
                columns: new[] { "PhrfTotA", "PhrfTotB" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "HandicapSystems",
                keyColumn: "Id",
                keyValue: new Guid("a1b2c3d4-0001-0000-0000-000000000002"),
                columns: new[] { "Description", "PhrfTotA", "PhrfTotB" },
                values: new object[] { "corrected = elapsed_sec × A / (B + rating). A and B default to 600. Uses the same PHRF rating as ToD but requires no course distance.", null, null });

            migrationBuilder.UpdateData(
                table: "HandicapSystems",
                keyColumn: "Id",
                keyValue: new Guid("a1b2c3d4-0001-0000-0000-000000000003"),
                columns: new[] { "PhrfTotA", "PhrfTotB" },
                values: new object[] { null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhrfTotB",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "PhrfTotA",
                table: "HandicapSystems");

            migrationBuilder.DropColumn(
                name: "PhrfTotB",
                table: "HandicapSystems");

            migrationBuilder.UpdateData(
                table: "HandicapSystems",
                keyColumn: "Id",
                keyValue: new Guid("a1b2c3d4-0001-0000-0000-000000000002"),
                column: "Description",
                value: "corrected = elapsed_sec × 600 / (600 + rating). Uses the same PHRF rating as ToD but requires no course distance.");
        }
    }
}
