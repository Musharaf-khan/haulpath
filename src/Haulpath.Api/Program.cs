using Azure.Messaging.ServiceBus;
using Haulpath.Api.Loads;
using Haulpath.Api.Messaging;
using Haulpath.Contracts;

var b = WebApplication.CreateBuilder(args);
var cs = b.Configuration["ServiceBus:ConnectionString"];
if (!string.IsNullOrEmpty(cs))
{
    b.Services.AddSingleton(new ServiceBusClient(cs));
    b.Services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender("load-posted"));
    b.Services.AddSingleton<ILoadPublisher, ServiceBusLoadPublisher>();
}
var app = b.Build();

app.MapGet("/healthz", () => Results.Ok("ok"));
app.MapPost("/loads", async (PostLoadRequest req, ILoadPublisher pub, CancellationToken ct) =>
{
    var errors = req.Validate();
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    var msg = new LoadPosted(Guid.NewGuid(), req.Region!.Trim().ToUpperInvariant(), req.Equipment!, req.WeightLbs, DateTimeOffset.UtcNow);
    try { await pub.PublishAsync(msg, ct); }
    catch (PublishUnavailableException)
    {
        return Results.Problem("Message bus unavailable, retry shortly", statusCode: 503);
    }
    return Results.Accepted($"/loads/{msg.LoadId}", new { loadId = msg.LoadId });
});
app.Run();
public partial class Program;
