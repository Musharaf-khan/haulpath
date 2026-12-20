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
