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
