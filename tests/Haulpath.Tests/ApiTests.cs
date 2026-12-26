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
    [InlineData("Texas", "reefer", 100)]
    [InlineData("T1", "reefer", 100)]
    [InlineData("TX", "reefer", 100001)]
    public async Task Invalid_returns_400_and_publishes_nothing(string region, string eq, int w)
    {
        var (c, f) = Make();
        var r = await c.PostAsJsonAsync("/loads", new { region, equipment = eq, weightLbs = w });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(f.Sent);
    }

    [Fact]
    public async Task Messy_case_and_whitespace_are_normalized_before_publishing()
    {
        var (c, f) = Make();
        var r = await c.PostAsJsonAsync("/loads", new { region = " tx ", equipment = " Reefer ", weightLbs = 40000 });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Single(f.Sent);
        Assert.Equal("TX", f.Sent[0].Region);
        Assert.Equal("reefer", f.Sent[0].Equipment);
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

public class PublisherFailureTests
{
    sealed class ThrowingSender(Exception e) : Azure.Messaging.ServiceBus.ServiceBusSender
    {
        public override Task SendMessageAsync(Azure.Messaging.ServiceBus.ServiceBusMessage m, CancellationToken ct = default) => throw e;
    }

    public static TheoryData<Exception> AuthFailures => new()
    {
        new UnauthorizedAccessException("no Data Sender role yet"),
        new Azure.Identity.AuthenticationFailedException("token"),
        new Azure.Identity.CredentialUnavailableException("no managed identity"),
    };

    [Theory]
    [MemberData(nameof(AuthFailures))]
    public async Task Auth_failures_surface_as_unavailable_not_500(Exception e)
    {
        var p = new ServiceBusLoadPublisher(new ThrowingSender(e));
        await Assert.ThrowsAsync<PublishUnavailableException>(() =>
            p.PublishAsync(new LoadPosted(Guid.NewGuid(), "TX", "reefer", 1, DateTimeOffset.UtcNow), default));
    }

    [Fact]
    public void Client_options_fail_fast_instead_of_hanging()
    {
        var o = ServiceBusLoadPublisher.ClientOptions();
        Assert.True(o.RetryOptions.TryTimeout <= TimeSpan.FromSeconds(5));
        Assert.True(o.RetryOptions.MaxRetries <= 2);
    }
}
