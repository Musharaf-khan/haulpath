using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Haulpath.Contracts;

public static class Telemetry
{
    public const string Name = "Haulpath";
    public static readonly ActivitySource Source = new(Name);
    public static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Posted = Meter.CreateCounter<long>("haulpath.loads.posted");
    public static readonly Counter<long> Matched = Meter.CreateCounter<long>("haulpath.loads.matched");
    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>("haulpath.loads.deadlettered");
}
