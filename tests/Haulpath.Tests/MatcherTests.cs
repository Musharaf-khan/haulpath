using Haulpath.Contracts;
using Haulpath.Worker.Data;
using Haulpath.Worker.Matching;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace Haulpath.Tests;

public sealed class SimpleFactory(DbContextOptions<HaulpathDb> o) : IDbContextFactory<HaulpathDb>
{
    public HaulpathDb CreateDbContext() => new(o);
}

public class SqlFixture : IAsyncLifetime
{
    readonly MsSqlContainer _c = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    public IDbContextFactory<HaulpathDb> Factory = null!;
    public async Task InitializeAsync()
    {
        await _c.StartAsync();
        Factory = new SimpleFactory(
            new DbContextOptionsBuilder<HaulpathDb>().UseSqlServer(_c.GetConnectionString()).Options);
        await using var db = Factory.CreateDbContext();
        await db.Database.EnsureCreatedAsync();
        db.Carriers.Add(new Carrier { Name = "Acme", Region = "TX", Equipment = "reefer" });
        await db.SaveChangesAsync();
    }
    public Task DisposeAsync() => _c.DisposeAsync().AsTask();
}

public class MatcherTests(SqlFixture fx) : IClassFixture<SqlFixture>
{
    static LoadPosted L(string region = "TX", string eq = "reefer", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), region, eq, 1000, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Matches_carrier_by_region_and_equipment()
    {
        var m = new LoadMatcher(fx.Factory);
        Assert.Equal(MatchOutcome.Matched, await m.HandleAsync(L(), default));
    }

    [Fact]
    public async Task No_carrier_returns_NoCarrier()
    {
        var m = new LoadMatcher(fx.Factory);
        Assert.Equal(MatchOutcome.NoCarrier, await m.HandleAsync(L("ZZ", "flatbed"), default));
    }

    [Fact]
    public async Task Redelivered_load_returns_Duplicate_and_one_row()
    {
        var m = new LoadMatcher(fx.Factory); var load = L();
        Assert.Equal(MatchOutcome.Matched, await m.HandleAsync(load, default));
        Assert.Equal(MatchOutcome.Duplicate, await m.HandleAsync(load, default));
        await using var db = fx.Factory.CreateDbContext();
        Assert.Equal(1, await db.Matches.CountAsync(x => x.LoadId == load.LoadId));
    }

    [Fact]
    public async Task Concurrent_double_delivery_yields_one_row()
    {
        var m = new LoadMatcher(fx.Factory); var load = L();
        var r = await Task.WhenAll(m.HandleAsync(load, default), m.HandleAsync(load, default));
        Assert.Equal(new[] { MatchOutcome.Matched, MatchOutcome.Duplicate }, r.OrderBy(x => x).ToArray());
        await using var db = fx.Factory.CreateDbContext();
        Assert.Equal(1, await db.Matches.CountAsync(x => x.LoadId == load.LoadId));
    }
}
