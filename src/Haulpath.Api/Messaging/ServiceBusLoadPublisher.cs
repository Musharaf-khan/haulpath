using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Haulpath.Contracts;

namespace Haulpath.Api.Messaging;

public sealed class ServiceBusLoadPublisher(ServiceBusSender sender) : ILoadPublisher
{
    /// <summary>Fail fast: a request should get a 503 in seconds, not hang through 3 x 60s retries.</summary>
    public static ServiceBusClientOptions ClientOptions() => new()
    {
        RetryOptions = new ServiceBusRetryOptions { TryTimeout = TimeSpan.FromSeconds(5), MaxRetries = 2 },
    };

    public async Task PublishAsync(LoadPosted msg, CancellationToken ct)
    {
        var sb = new ServiceBusMessage(JsonSerializer.Serialize(msg))
        {
            MessageId = msg.LoadId.ToString(),
            ContentType = "application/json",
        };
        var act = System.Diagnostics.Activity.Current;
        if (act is not null) sb.ApplicationProperties["traceparent"] = act.Id;
        try { await sender.SendMessageAsync(sb, ct); }
        catch (Exception e) when (e is ServiceBusException or TimeoutException or InvalidOperationException
            or UnauthorizedAccessException            // Data Sender role missing or still propagating
            or Azure.Identity.AuthenticationFailedException) // managed identity unavailable (incl. CredentialUnavailableException)
        {
            throw new PublishUnavailableException("Message bus unavailable", e);
        }
    }
}
