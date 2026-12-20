// __NAME__ — scaffolded by platform/new-service. Replace the sample endpoint with real work.
var app = WebApplication.CreateBuilder(args).Build();
app.MapGet("/healthz", () => Results.Ok("ok"));
app.MapGet("/", () => Results.Ok(new { service = "__NAME__" }));
app.Run();
