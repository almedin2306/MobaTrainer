using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AiAgents.MobaCoach.Infrastructure;

/// <summary>
/// Lets "dotnet ef migrations add" run against this library without starting the web host.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MobaCoachDbContext>
{
    public MobaCoachDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MobaCoachDbContext>().UseSqlite("Data Source=design.db").Options);
}
