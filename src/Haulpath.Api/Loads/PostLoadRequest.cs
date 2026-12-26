using Haulpath.Contracts;

namespace Haulpath.Api.Loads;

public sealed record PostLoadRequest(string? Region, string? Equipment, int WeightLbs)
{
    public Dictionary<string, string[]> Validate()
    {
        var e = new Dictionary<string, string[]>();
        if (!LoadRules.TryNormalizeRegion(Region, out _)) e["region"] = ["two-letter code, e.g. TX"];
        if (!LoadRules.TryNormalizeEquipment(Equipment, out _)) e["equipment"] = [$"one of {string.Join(",", Contracts.Equipment.All)}"];
        if (!LoadRules.IsValidWeight(WeightLbs)) e["weightLbs"] = [$"must be 1..{LoadRules.MaxWeightLbs}"];
        return e;
    }

    /// <summary>Canonical region/equipment for the published message. Call only after Validate() passes.</summary>
    public (string Region, string Equipment) Normalized()
    {
        LoadRules.TryNormalizeRegion(Region, out var region);
        LoadRules.TryNormalizeEquipment(Equipment, out var equipment);
        return (region, equipment);
    }
}
