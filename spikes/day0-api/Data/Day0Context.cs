using Microsoft.EntityFrameworkCore;

namespace Day0Api.Data;

public sealed class Day0Check
{
    public int Id { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string Note { get; set; } = "";
}

public sealed class Day0Context(DbContextOptions<Day0Context> options) : DbContext(options)
{
    public DbSet<Day0Check> Day0Checks => Set<Day0Check>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Day0Check>(e =>
        {
            e.ToTable("Day0Check");
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(0)");
            e.Property(x => x.Note).HasMaxLength(200);
        });
    }
}

/// <summary>Used only by `dotnet ef migrations add`.</summary>
internal sealed class Day0ContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<Day0Context>
{
    public Day0Context CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<Day0Context>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=Day0Design;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
