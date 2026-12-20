using System.Text.Json;
using Haulpath.Contracts;
using Haulpath.Worker.Matching;

namespace Haulpath.Worker;

public enum ConsumeResult { Complete, Abandon, DeadLetter }

public class ConsumeLogic(ILoadMatcher matcher)
{
    public async Task<ConsumeResult> ProcessAsync(string body, CancellationToken ct)
    {
        LoadPosted? msg;
        try { msg = JsonSerializer.Deserialize<LoadPosted>(body); }
        catch (JsonException) { return ConsumeResult.DeadLetter; }
        if (msg is null || msg.LoadId == Guid.Empty) return ConsumeResult.DeadLetter;
        try
        {
            await matcher.HandleAsync(msg, ct);   // Matched/NoCarrier/Duplicate are all terminal
            return ConsumeResult.Complete;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return ConsumeResult.Abandon; }
    }
}
