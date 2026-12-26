using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Azure.Messaging.ServiceBus;
using Haulpath.Api.Loads;
using Haulpath.Api.Messaging;
using Haulpath.Contracts;

var b = WebApplication.CreateBuilder(args);
var cs = b.Configuration["ServiceBus:ConnectionString"];
var fqns = b.Configuration["ServiceBus:FullyQualifiedNamespace"];
if (!string.IsNullOrEmpty(cs) || !string.IsNullOrEmpty(fqns))
{
    // Local: emulator connection string. Azure: managed identity, no keys.
    b.Services.AddSingleton(_ => !string.IsNullOrEmpty(cs)
        ? new ServiceBusClient(cs, ServiceBusLoadPublisher.ClientOptions())
        : new ServiceBusClient(fqns, new Azure.Identity.DefaultAzureCredential(), ServiceBusLoadPublisher.ClientOptions()));
    b.Services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender("load-posted"));
    b.Services.AddSingleton<ILoadPublisher, ServiceBusLoadPublisher>();
}
b.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("haulpath-api"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation().AddSource(Telemetry.Name))
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddMeter(Telemetry.Name));
if (!string.IsNullOrEmpty(b.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
    b.Services.AddOpenTelemetry().UseOtlpExporter();
if (!string.IsNullOrEmpty(b.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    b.Services.AddOpenTelemetry().UseAzureMonitor();
var app = b.Build();

app.MapGet("/healthz", () => Results.Ok("ok"));
app.MapPost("/loads", async (PostLoadRequest req, ILoadPublisher pub, CancellationToken ct) =>
{
    var errors = req.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    var (region, equipment) = req.Normalized();
    var msg = new LoadPosted(Guid.NewGuid(), region, equipment, req.WeightLbs, DateTimeOffset.UtcNow);
    try { await pub.PublishAsync(msg, ct); }
    catch (PublishUnavailableException)
    {
        return Results.Problem("Message bus unavailable, retry shortly", statusCode: 503);
    }
    Telemetry.Posted.Add(1);
    return Results.Accepted($"/loads/{msg.LoadId}", new { loadId = msg.LoadId });
});
app.Run();
public partial class Program;
