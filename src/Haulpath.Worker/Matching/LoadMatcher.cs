using Haulpath.Contracts;
using Haulpath.Worker.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Haulpath.Worker.Matching;

public enum MatchOutcome { Matched, NoCarrier, Duplicate }

public interface ILoadMatcher { Task<MatchOutcome> HandleAsync(LoadPosted msg, CancellationToken ct); }

public class LoadMatcher(IDbContextFactory<HaulpathDb> factory) : ILoadMatcher
{
    public async Task<MatchOutcome> HandleAsync(LoadPosted msg, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var carrier = await db.Carriers
            .Where(c => c.Region == msg.Region && c.Equipment == msg.Equipment)
            .OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
        if (carrier is null) return MatchOutcome.NoCarrier;

        db.Matches.Add(new Match { LoadId = msg.LoadId, CarrierId = carrier.Id, MatchedAt = DateTimeOffset.UtcNow });
        try
        {
            await db.SaveChangesAsync(ct);
            return MatchOutcome.Matched;
        }
        // Idempotency: the unique index on LoadId is the source of truth, not a prior SELECT.
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return MatchOutcome.Duplicate;
        }
    }
}
