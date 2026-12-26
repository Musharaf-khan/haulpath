using System.Text.Json;
using Haulpath.Contracts;
using Haulpath.Worker;
using Haulpath.Worker.Matching;

namespace Haulpath.Tests;

public class ConsumerTests
{
    sealed class FakeMatcher(Func<MatchOutcome> f) : ILoadMatcher
    {
        public Task<MatchOutcome> HandleAsync(LoadPosted m, CancellationToken ct) => Task.FromResult(f());
    }
    static string Body() => JsonSerializer.Serialize(new LoadPosted(Guid.NewGuid(), "TX", "reefer", 10, DateTimeOffset.UtcNow));
    static ConsumeLogic Logic(Func<MatchOutcome> f) => new(new FakeMatcher(f));

    [Fact] public async Task Malformed_json_returns_DeadLetter() =>
        Assert.Equal(ConsumeResult.DeadLetter, await Logic(() => MatchOutcome.Matched).ProcessAsync("{not json", default));

    [Fact] public async Task Matcher_exception_returns_Abandon() =>
        Assert.Equal(ConsumeResult.Abandon, await Logic(() => throw new InvalidOperationException()).ProcessAsync(Body(), default));

    [Fact] public async Task Duplicate_outcome_returns_Complete() =>
        Assert.Equal(ConsumeResult.Complete, await Logic(() => MatchOutcome.Duplicate).ProcessAsync(Body(), default));

    [Fact] public async Task Matched_returns_Complete() =>
        Assert.Equal(ConsumeResult.Complete, await Logic(() => MatchOutcome.Matched).ProcessAsync(Body(), default));
}

public class TracingTests
{
    sealed class Ok : ILoadMatcher
    {
        public Task<MatchOutcome> HandleAsync(LoadPosted m, CancellationToken ct) => Task.FromResult(MatchOutcome.Matched);
    }

    [Fact]
    public async Task Trace_context_propagates_from_api_to_worker()
    {
        var seen = new List<System.Diagnostics.Activity>();
        using var l = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = s => s.Name == Telemetry.Name,
            Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) => System.Diagnostics.ActivitySamplingResult.AllData,
            ActivityStarted = a => { lock (seen) seen.Add(a); },
        };
        System.Diagnostics.ActivitySource.AddActivityListener(l);
        using var parent = Telemetry.Source.StartActivity("publish")!;
        var body = JsonSerializer.Serialize(new LoadPosted(Guid.NewGuid(), "TX", "reefer", 1, DateTimeOffset.UtcNow));
        await new ConsumeLogic(new Ok()).ProcessAsync(body, default, parent.Id);
        Assert.Single(seen.ToArray(), a => a.OperationName == "consume LoadPosted" && a.TraceId == parent.TraceId && a.ParentId == parent.Id);
    }
}

public class ReviewFixTests
{
    sealed class Ok : ILoadMatcher
    {
        public int Calls;
        public LoadPosted? Seen;
        public Task<MatchOutcome> HandleAsync(LoadPosted m, CancellationToken ct) { Calls++; Seen = m; return Task.FromResult(MatchOutcome.NoCarrier); }
    }

    [Theory]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000001","Region":null,"Equipment":"reefer","WeightLbs":1}""")]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000002","Region":"TX","Equipment":"","WeightLbs":1}""")]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000003","Region":"TX","Equipment":"reefer","WeightLbs":0}""")]
    public async Task Message_with_missing_fields_is_dead_lettered_not_silently_completed(string body)
    {
        var m = new Ok();
        Assert.Equal(ConsumeResult.DeadLetter, await new ConsumeLogic(m).ProcessAsync(body, default));
        Assert.Equal(0, m.Calls);
    }

    [Theory]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000004","Region":"TX","Equipment":"spaceship","WeightLbs":1}""")]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000005","Region":"Texas","Equipment":"reefer","WeightLbs":1}""")]
    [InlineData("""{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000006","Region":"TX","Equipment":"reefer","WeightLbs":100001}""")]
    public async Task Message_the_api_would_reject_is_dead_lettered(string body)
    {
        var m = new Ok();
        Assert.Equal(ConsumeResult.DeadLetter, await new ConsumeLogic(m).ProcessAsync(body, default));
        Assert.Equal(0, m.Calls);
    }

    [Fact]
    public async Task Lowercase_region_and_equipment_are_normalized_before_matching()
    {
        var m = new Ok();
        var body = """{"LoadId":"6f1c2b9e-1111-4c1a-9a1a-000000000007","Region":" tx ","Equipment":" Reefer ","WeightLbs":42000}""";
        Assert.Equal(ConsumeResult.Complete, await new ConsumeLogic(m).ProcessAsync(body, default));
        Assert.Equal("TX", m.Seen!.Region);
        Assert.Equal("reefer", m.Seen.Equipment);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 8)]
    [InlineData(5, 20)]
    [InlineData(50, 20)]
    public void Abandon_backoff_grows_and_stays_under_lock_duration(int deliveryCount, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), ConsumeLogic.AbandonDelay(deliveryCount));

    [Fact]
    public void Worker_db_uses_retrying_execution_strategy_for_paused_serverless_sql()
    {
        var b = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Haulpath.Worker.Data.HaulpathDb>();
        Haulpath.Worker.Data.WorkerDb.Configure(b, "Server=x;Database=y;TrustServerCertificate=True");
        using var db = new Haulpath.Worker.Data.HaulpathDb(b.Options);
        Assert.True(db.Database.CreateExecutionStrategy().RetriesOnFailure);
    }
}
