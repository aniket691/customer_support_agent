using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SupportAgent.Infrastructure.Persistence;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Server=localhost;Port=3306;Database=ai_support_agent;User=root;Password=admin";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connectionString).Options;
        return new AppDbContext(options);
    }
}
