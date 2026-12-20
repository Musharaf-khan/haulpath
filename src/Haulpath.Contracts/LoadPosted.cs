namespace Haulpath.Contracts;

public sealed record LoadPosted(Guid LoadId, string Region, string Equipment, int WeightLbs, DateTimeOffset PostedAt);

public static class Equipment
{
    public static readonly string[] All = { "dryvan", "reefer", "flatbed" };
}
