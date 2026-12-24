using Microsoft.EntityFrameworkCore;
using AiAgents.MobaCoach.Domain.Entities;

namespace AiAgents.MobaCoach.Infrastructure;

/// <summary>
/// Entity Framework Core database context for MobaCoach.
/// Stores training sessions, metrics history, and coach advice.
/// </summary>
public class MobaCoachDbContext : DbContext
{
    public MobaCoachDbContext(DbContextOptions<MobaCoachDbContext> options)
        : base(options)
    {
    }

    public DbSet<TrainingSession> Sessions => Set<TrainingSession>();
    public DbSet<MetricsSnapshot> MetricsSnapshots => Set<MetricsSnapshot>();
    public DbSet<CoachAdvice> CoachAdvices => Set<CoachAdvice>();
    public DbSet<AdviceEffectiveness> AdviceEffectiveness => Set<AdviceEffectiveness>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // TrainingSession configuration
        modelBuilder.Entity<TrainingSession>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PlayerId).HasMaxLength(100);
            entity.Property(e => e.Status).HasConversion<int>();
            entity.Property(e => e.CurrentDrill).HasConversion<int>();
            entity.Property(e => e.DifficultyLevel).HasConversion<int>();

            entity.HasIndex(e => e.PlayerId);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAt);

            // Configure relationships
            entity.HasMany(e => e.MetricsHistory)
                  .WithOne()
                  .HasForeignKey(m => m.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.AdviceHistory)
                  .WithOne()
                  .HasForeignKey(a => a.SessionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // MetricsSnapshot configuration
        modelBuilder.Entity<MetricsSnapshot>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.Timestamp);
        });

        // CoachAdvice configuration
        modelBuilder.Entity<CoachAdvice>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Ignore(e => e.NeedsSave);
            entity.Property(e => e.AdviceKey).HasMaxLength(50);
            entity.Property(e => e.Advice).HasMaxLength(500);
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.Property(e => e.CurrentDrill).HasConversion<int>();
            entity.Property(e => e.CurrentDifficulty).HasConversion<int>();
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.Timestamp);
        });

        // What the coach learned, one row per player and advice type
        modelBuilder.Entity<AdviceEffectiveness>(entity =>
        {
            entity.HasKey(e => new { e.PlayerId, e.AdviceKey });
            entity.Property(e => e.PlayerId).HasMaxLength(100);
            entity.Property(e => e.AdviceKey).HasMaxLength(50);
        });
    }
}