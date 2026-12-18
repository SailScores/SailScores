using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailScores.Database.Migrations
{
    /// <inheritdoc />
    public partial class DropScoreCodeIntFormulaValue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Bridge triggers from the int -> decimal changeover, created by hand outside EF.
            // A database built from migrations never has them.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ScoreCodes_FormulaValue_IntToDecimal];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ScoreCodes_FormulaValue_DecimalToInt];");

            migrationBuilder.DropColumn(
                name: "FormulaValue",
                table: "ScoreCodes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FormulaValue",
                table: "ScoreCodes",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE [dbo].[ScoreCodes] SET [FormulaValue] = CONVERT(int, FLOOR([FormulaValue_Decimal])) " +
                "WHERE [FormulaValue_Decimal] IS NOT NULL;");
        }
    }
}
