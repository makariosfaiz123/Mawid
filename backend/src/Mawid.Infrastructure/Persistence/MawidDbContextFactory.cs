using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Mawid.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef</c>; the API builds its context from configuration.</summary>
internal sealed class MawidDbContextFactory : IDesignTimeDbContextFactory<MawidDbContext>
{
    public MawidDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                               ?? @"Server=(localdb)\MSSQLLocalDB;Database=MawidDesign;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<MawidDbContext>().UseSqlServer(connectionString).Options;
        return new MawidDbContext(options);
    }
}
