using OpenTelemetry;
using Haulpath.Contracts;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
using Azure.Monitor.OpenTelemetry.Exporter;
using Azure.Messaging.ServiceBus;
using Haulpath.Worker;
using Haulpath.Worker.Data;
using Haulpath.Worker.Matching;
using Microsoft.EntityFrameworkCore;

var b = Host.CreateApplicationBuilder(args);
b.Services.AddDbContextFactory<HaulpathDb>(o => WorkerDb.Configure(o, b.Configuration["Sql:ConnectionString"]));
var sbCs = b.Configuration["ServiceBus:ConnectionString"];
b.Services.AddSingleton(_ => !string.IsNullOrEmpty(sbCs)
    ? new ServiceBusClient(sbCs)
    : new ServiceBusClient(b.Configuration["ServiceBus:FullyQualifiedNamespace"], new Azure.Identity.DefaultAzureCredential()));
b.Services.AddSingleton<ILoadMatcher, LoadMatcher>();
b.Services.AddSingleton<ConsumeLogic>();
b.Services.AddHostedService<LoadConsumer>();
var appi = b.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
b.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("haulpath-worker"))
    .WithTracing(t =>
    {
        t.AddSource(Telemetry.Name);
        if (!string.IsNullOrEmpty(appi)) t.AddAzureMonitorTraceExporter(o => o.ConnectionString = appi);
    })
    .WithMetrics(m =>
    {
        m.AddMeter(Telemetry.Name);
        if (!string.IsNullOrEmpty(appi)) m.AddAzureMonitorMetricExporter(o => o.ConnectionString = appi);
    });
if (!string.IsNullOrEmpty(b.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
    b.Services.AddOpenTelemetry().UseOtlpExporter();
var host = b.Build();

// Demo bootstrap (no migrations by design: YAGNI for a demo schema).
using (var scope = host.Services.CreateScope())
{
    var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<HaulpathDb>>().CreateDbContextAsync();
    for (var i = 0; ; i++)
    {
        try { await db.Database.EnsureCreatedAsync(); break; }
        catch when (i < 30) { await Task.Delay(2000); }   // SQL container may still be starting
    }
    if (!await db.Carriers.AnyAsync())
    {
        db.Carriers.AddRange(
            new Carrier { Name = "Acme Reefer", Region = "TX", Equipment = "reefer" },
            new Carrier { Name = "Lone Star Dry", Region = "TX", Equipment = "dryvan" },
            new Carrier { Name = "Plains Flatbed", Region = "KS", Equipment = "flatbed" });
        await db.SaveChangesAsync();
    }
}
host.Run();
