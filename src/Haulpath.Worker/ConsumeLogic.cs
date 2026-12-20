using System.Text.Json;
using Haulpath.Contracts;
using Haulpath.Worker.Matching;

namespace Haulpath.Worker;

public enum ConsumeResult { Complete, Abandon, DeadLetter }

public class ConsumeLogic(ILoadMatcher matcher)
{
    /// <summary>Back off before abandoning so a transient outage (e.g. serverless SQL resuming)
    /// doesn't burn all 5 deliveries in seconds. Capped at 20s to stay under the 30s message lock.</summary>
    public static TimeSpan AbandonDelay(int deliveryCount) =>
        TimeSpan.FromSeconds(Math.Min(20, Math.Pow(2, Math.Clamp(deliveryCount, 1, 10))));

    public async Task<ConsumeResult> ProcessAsync(string body, CancellationToken ct, string? traceparent = null)
    {
        using var act = Telemetry.Source.StartActivity("consume LoadPosted", System.Diagnostics.ActivityKind.Consumer, traceparent);
        LoadPosted? msg;
        try { msg = JsonSerializer.Deserialize<LoadPosted>(body); }
        catch (JsonException) { Telemetry.DeadLettered.Add(1); return ConsumeResult.DeadLetter; }
        if (msg is null || msg.LoadId == Guid.Empty || string.IsNullOrWhiteSpace(msg.Region)
            || string.IsNullOrWhiteSpace(msg.Equipment) || msg.WeightLbs <= 0) { Telemetry.DeadLettered.Add(1); return ConsumeResult.DeadLetter; }
        try
        {
            var outcome = await matcher.HandleAsync(msg, ct);   // Matched/NoCarrier/Duplicate are all terminal
            if (outcome == MatchOutcome.Matched) Telemetry.Matched.Add(1);
            return ConsumeResult.Complete;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return ConsumeResult.Abandon; }
    }
}
