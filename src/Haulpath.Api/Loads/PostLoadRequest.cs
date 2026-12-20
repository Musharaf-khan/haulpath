using Haulpath.Contracts;

namespace Haulpath.Api.Loads;

public sealed record PostLoadRequest(string? Region, string? Equipment, int WeightLbs)
{
    public Dictionary<string, string[]> Validate()
    {
        var e = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Region)) e["region"] = ["required"];
        if (Equipment is null || !Contracts.Equipment.All.Contains(Equipment)) e["equipment"] = [$"one of {string.Join(",", Contracts.Equipment.All)}"];
        if (WeightLbs <= 0) e["weightLbs"] = ["must be > 0"];
        return e;
    }
}
