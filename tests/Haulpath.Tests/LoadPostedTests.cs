using System.Text.Json;
using Haulpath.Contracts;

namespace Haulpath.Tests;

public class LoadPostedTests
{
    [Fact]
    public void Serializes_roundtrip()
    {
        var m = new LoadPosted(Guid.NewGuid(), "TX", "reefer", 42000, DateTimeOffset.UtcNow);
        var back = JsonSerializer.Deserialize<LoadPosted>(JsonSerializer.Serialize(m));
        Assert.Equal(m, back);
        Assert.Contains("reefer", Equipment.All);
    }

    [Theory]
    [InlineData("TX", "reefer", 42000, true)]
    [InlineData(" tx ", " Reefer ", 42000, true)]
    [InlineData("TX", "reefer", 100000, true)]
    [InlineData("TX", "reefer", 100001, false)]
    [InlineData("TX", "reefer", 0, false)]
    [InlineData("Texas", "reefer", 100, false)]
    [InlineData("TX", "spaceship", 100, false)]
    public void TryNormalize_applies_the_shared_load_rules(string region, string equipment, int weight, bool valid)
    {
        var m = new LoadPosted(Guid.NewGuid(), region, equipment, weight, DateTimeOffset.UtcNow);
        Assert.Equal(valid, m.TryNormalize(out var n));
        if (valid) { Assert.Equal("TX", n.Region); Assert.Equal("reefer", n.Equipment); }
    }

    [Fact]
    public void Empty_load_id_is_invalid()
    {
        var m = new LoadPosted(Guid.Empty, "TX", "reefer", 100, DateTimeOffset.UtcNow);
        Assert.False(m.TryNormalize(out _));
    }
}
