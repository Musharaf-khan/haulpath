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
}
