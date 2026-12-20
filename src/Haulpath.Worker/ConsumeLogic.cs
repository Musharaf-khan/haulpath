using System.Text.Json;
using Haulpath.Contracts;
using Haulpath.Worker.Matching;

namespace Haulpath.Worker;

public enum ConsumeResult { Complete, Abandon, DeadLetter }

public class ConsumeLogic(ILoadMatcher matcher)
{
    public async Task<ConsumeResult> ProcessAsync(string body, CancellationToken ct, string? traceparent = null)
    {
        using var act = Telemetry.Source.StartActivity("consume LoadPosted", System.Diagnostics.ActivityKind.Consumer, traceparent);
        LoadPosted? msg;
        try { msg = JsonSerializer.Deserialize<LoadPosted>(body); }
        catch (JsonException) { Telemetry.DeadLettered.Add(1); return ConsumeResult.DeadLetter; }
        if (msg is null || msg.LoadId == Guid.Empty) { Telemetry.DeadLettered.Add(1); return ConsumeResult.DeadLetter; }
        try
        {
            var outcome = await matcher.HandleAsync(msg, ct);   // Matched/NoCarrier/Duplicate are all terminal
            if (outcome == MatchOutcome.Matched) Telemetry.Matched.Add(1);
            return ConsumeResult.Complete;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return ConsumeResult.Abandon; }
    }
}
