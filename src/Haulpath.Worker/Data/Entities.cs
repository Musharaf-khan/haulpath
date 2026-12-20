using Microsoft.EntityFrameworkCore;

namespace Haulpath.Worker.Data;

public class Carrier
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Region { get; set; } = "";
    public string Equipment { get; set; } = "";
}

public class Match
{
    public int Id { get; set; }
    public Guid LoadId { get; set; }
    public int CarrierId { get; set; }
    public DateTimeOffset MatchedAt { get; set; }
}

public class HaulpathDb(DbContextOptions<HaulpathDb> o) : DbContext(o)
{
    public DbSet<Carrier> Carriers => Set<Carrier>();
    public DbSet<Match> Matches => Set<Match>();
    protected override void OnModelCreating(ModelBuilder m) =>
        m.Entity<Match>().HasIndex(x => x.LoadId).IsUnique();
}
