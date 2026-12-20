using System.Net;
using System.Net.Http.Json;
using Haulpath.Api.Messaging;
using Haulpath.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Haulpath.Tests;

public class ApiTests
{
    sealed class Fake : ILoadPublisher
    {
        public List<LoadPosted> Sent = new();
        public bool Down;
        public Task PublishAsync(LoadPosted m, CancellationToken ct)
        {
            if (Down) throw new PublishUnavailableException("down");
            Sent.Add(m); return Task.CompletedTask;
        }
    }

    static (HttpClient c, Fake f) Make(bool down = false)
    {
        var f = new Fake { Down = down };
        var app = new WebApplicationFactory<Haulpath.Api.ApiMarker>().WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => { s.AddSingleton<ILoadPublisher>(f); }));
        return (app.CreateClient(), f);
    }

    [Fact]
    public async Task Valid_post_returns_202_and_publishes_once()
    {
        var (c, f) = Make();
        var r = await c.PostAsJsonAsync("/loads", new { region = "TX", equipment = "reefer", weightLbs = 40000 });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Single(f.Sent);
        Assert.Equal("TX", f.Sent[0].Region);
    }

    [Theory]
    [InlineData("", "reefer", 100)]
    [InlineData("TX", "reefer", 0)]
    [InlineData("TX", "reefer", -5)]
    [InlineData("TX", "spaceship", 100)]
    public async Task Invalid_returns_400_and_publishes_nothing(string region, string eq, int w)
    {
        var (c, f) = Make();
        var r = await c.PostAsJsonAsync("/loads", new { region, equipment = eq, weightLbs = w });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(f.Sent);
    }

    [Fact]
    public async Task Publisher_unavailable_returns_503()
    {
        var (c, _) = Make(down: true);
        var r = await c.PostAsJsonAsync("/loads", new { region = "TX", equipment = "reefer", weightLbs = 100 });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }

    [Fact]
    public async Task Healthz_ok()
    {
        var (c, _) = Make();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/healthz")).StatusCode);
    }
}

public class ApiWiringTests
{
    [Fact]
    public void Managed_identity_config_registers_servicebus_publisher()
    {
        var app = new WebApplicationFactory<Haulpath.Api.ApiMarker>().WithWebHostBuilder(b =>
            b.UseSetting("ServiceBus:FullyQualifiedNamespace", "sb-test.servicebus.windows.net"));
        using var scope = app.Services.CreateScope();
        Assert.IsType<ServiceBusLoadPublisher>(scope.ServiceProvider.GetRequiredService<ILoadPublisher>());
    }
}
