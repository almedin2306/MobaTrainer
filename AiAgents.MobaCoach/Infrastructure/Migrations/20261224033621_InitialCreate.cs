using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiAgents.MobaCoach.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentDrill = table.Column<int>(type: "INTEGER", nullable: false),
                    DifficultyLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    GameTimeSeconds = table.Column<double>(type: "REAL", nullable: false),
                    TickCount = table.Column<long>(type: "INTEGER", nullable: false),
                    TotalMinionDeaths = table.Column<int>(type: "INTEGER", nullable: false),
                    SuccessfulLastHits = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalSkillshotsFired = table.Column<int>(type: "INTEGER", nullable: false),
                    SkillshotsDodged = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalDamageTaken = table.Column<int>(type: "INTEGER", nullable: false),
                    Deaths = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalAbilitiesUsed = table.Column<int>(type: "INTEGER", nullable: false),
                    AbilitiesHit = table.Column<int>(type: "INTEGER", nullable: false),
                    EnemiesKilled = table.Column<int>(type: "INTEGER", nullable: false),
                    DifficultyAdjustments = table.Column<int>(type: "INTEGER", nullable: false),
                    DrillChanges = table.Column<int>(type: "INTEGER", nullable: false),
                    AdviceGiven = table.Column<int>(type: "INTEGER", nullable: false),
                    IterationsWithoutImprovement = table.Column<int>(type: "INTEGER", nullable: false),
                    ConsecutiveGoodEvaluations = table.Column<int>(type: "INTEGER", nullable: false),
                    LastRecordedScore = table.Column<double>(type: "REAL", nullable: false),
                    BestScore = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CoachAdvices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Advice = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    CurrentDrill = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentDifficulty = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachAdvices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CoachAdvices_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MetricsSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    GameTimeSeconds = table.Column<double>(type: "REAL", nullable: false),
                    LastHitPercentage = table.Column<double>(type: "REAL", nullable: false),
                    DodgePercentage = table.Column<double>(type: "REAL", nullable: false),
                    PositioningScore = table.Column<double>(type: "REAL", nullable: false),
                    OverallScore = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetricsSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MetricsSnapshots_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoachAdvices_SessionId",
                table: "CoachAdvices",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CoachAdvices_Timestamp",
                table: "CoachAdvices",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_MetricsSnapshots_SessionId",
                table: "MetricsSnapshots",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_MetricsSnapshots_Timestamp",
                table: "MetricsSnapshots",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_CreatedAt",
                table: "Sessions",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_PlayerId",
                table: "Sessions",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_Status",
                table: "Sessions",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CoachAdvices");

            migrationBuilder.DropTable(
                name: "MetricsSnapshots");

            migrationBuilder.DropTable(
                name: "Sessions");
        }
    }
}
