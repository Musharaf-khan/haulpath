using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Haulpath.Contracts;

namespace Haulpath.Api.Messaging;

public sealed class ServiceBusLoadPublisher(ServiceBusSender sender) : ILoadPublisher
{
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
        catch (Exception e) when (e is ServiceBusException or TimeoutException or InvalidOperationException)
        {
            throw new PublishUnavailableException("Message bus unavailable", e);
        }
    }
}
