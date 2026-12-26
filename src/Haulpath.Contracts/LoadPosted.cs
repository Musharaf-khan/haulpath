namespace Haulpath.Contracts;

public sealed record LoadPosted(Guid LoadId, string Region, string Equipment, int WeightLbs, DateTimeOffset PostedAt)
{
    /// <summary>
    /// Validates a load received from the wire and returns the canonical form the
    /// matcher queries by (region upper-case, equipment lower-case). The API and
    /// the worker share this so a message the API would reject can never be
    /// silently completed by the worker as "no carrier", and a load posted as
    /// "tx" / "Reefer" still matches a carrier stored as "TX" / "reefer".
    /// </summary>
    public bool TryNormalize(out LoadPosted normalized)
    {
        normalized = this;
        if (LoadId == Guid.Empty) return false;
        if (!LoadRules.TryNormalizeRegion(Region, out var region)) return false;
        if (!LoadRules.TryNormalizeEquipment(Equipment, out var equipment)) return false;
        if (!LoadRules.IsValidWeight(WeightLbs)) return false;
        normalized = this with { Region = region, Equipment = equipment };
        return true;
    }
}

public static class Equipment
{
    public static readonly string[] All = { "dryvan", "reefer", "flatbed" };
}

public static class LoadRules
{
    /// <summary>
    /// Sanity bound, not a legal payload limit: far above a standard truckload,
    /// low enough to reject corrupt or unit-confused weights (e.g. grams sent as
    /// pounds) before they are matched and stored.
    /// </summary>
    public const int MaxWeightLbs = 100_000;

    /// <summary>Regions are two-letter codes (the carrier table is keyed by them, e.g. "TX").</summary>
    public static bool TryNormalizeRegion(string? region, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(region)) return false;
        var r = region.Trim().ToUpperInvariant();
        if (r.Length != 2 || !char.IsAsciiLetterUpper(r[0]) || !char.IsAsciiLetterUpper(r[1])) return false;
        normalized = r;
        return true;
    }

    public static bool TryNormalizeEquipment(string? equipment, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(equipment)) return false;
        var e = equipment.Trim().ToLowerInvariant();
        if (!Equipment.All.Contains(e)) return false;
        normalized = e;
        return true;
    }

    public static bool IsValidWeight(int weightLbs) => weightLbs is > 0 and <= MaxWeightLbs;
}
