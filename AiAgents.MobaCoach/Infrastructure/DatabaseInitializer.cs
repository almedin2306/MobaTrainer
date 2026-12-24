using Microsoft.EntityFrameworkCore;

namespace AiAgents.MobaCoach.Infrastructure;

public static class DatabaseInitializer
{
    /// <summary>
    /// Create the database or bring an existing one up to date without losing data.
    /// The first version of the app used EnsureCreated, which leaves no migration history. For such a
    /// database, record the first migration as already applied, so only the later ones run.
    /// </summary>
    public static async Task MigrateAsync(MobaCoachDbContext db, CancellationToken ct = default)
    {
        var hasSessions = await TableExistsAsync(db, "Sessions", ct);
        var hasHistory = await TableExistsAsync(db, "__EFMigrationsHistory", ct);

        if (hasSessions && !hasHistory)
        {
            // Some of these databases got two columns added by hand, which left NULL in older sessions
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"Sessions\" SET " +
                "\"EnemiesKilled\" = COALESCE(\"EnemiesKilled\", 0), " +
                "\"ConsecutiveGoodEvaluations\" = COALESCE(\"ConsecutiveGoodEvaluations\", 0)", ct);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE \"__EFMigrationsHistory\" (" +
                "\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, " +
                "\"ProductVersion\" TEXT NOT NULL)", ct);

            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" VALUES ({0}, {1})",
                new object[] { db.Database.GetMigrations().First(), "8.0.0" }, ct);
        }

        await db.Database.MigrateAsync(ct);
    }

    private static async Task<bool> TableExistsAsync(MobaCoachDbContext db, string table, CancellationToken ct) =>
        await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {table}")
            .SingleAsync(ct) > 0;
}
