using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiAgents.MobaCoach.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCoachLearning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdviceKey",
                table: "CoachAdvices",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "GameTimeSeconds",
                table: "CoachAdvices",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<bool>(
                name: "WasEffective",
                table: "CoachAdvices",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AdviceEffectiveness",
                columns: table => new
                {
                    PlayerId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    AdviceKey = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    TimesGiven = table.Column<int>(type: "INTEGER", nullable: false),
                    TimesEffective = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdviceEffectiveness", x => new { x.PlayerId, x.AdviceKey });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdviceEffectiveness");

            migrationBuilder.DropColumn(
                name: "AdviceKey",
                table: "CoachAdvices");

            migrationBuilder.DropColumn(
                name: "GameTimeSeconds",
                table: "CoachAdvices");

            migrationBuilder.DropColumn(
                name: "WasEffective",
                table: "CoachAdvices");
        }
    }
}
