using Azure.Messaging.ServiceBus;

namespace Haulpath.Worker;

public class LoadConsumer(ServiceBusClient client, ConsumeLogic logic, ILogger<LoadConsumer> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await using var p = client.CreateProcessor("load-posted", new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = 4,
        });
        p.ProcessMessageAsync += async a =>
        {
            switch (await logic.ProcessAsync(a.Message.Body.ToString(), a.CancellationToken,
                a.Message.ApplicationProperties.TryGetValue("traceparent", out var tp) ? tp as string : null))
            {
                case ConsumeResult.Complete: await a.CompleteMessageAsync(a.Message, a.CancellationToken); break;
                case ConsumeResult.DeadLetter: await a.DeadLetterMessageAsync(a.Message, "malformed", "Body is not a valid LoadPosted (bad JSON or missing fields)", cancellationToken: a.CancellationToken); break;
                default:
                    log.LogWarning("Abandon {Id} attempt {N}", a.Message.MessageId, a.Message.DeliveryCount);
                    await Task.Delay(ConsumeLogic.AbandonDelay(a.Message.DeliveryCount), a.CancellationToken);
                    await a.AbandonMessageAsync(a.Message, cancellationToken: a.CancellationToken); break;
            }
        };
        p.ProcessErrorAsync += e => { log.LogError(e.Exception, "bus error {Src}", e.ErrorSource); return Task.CompletedTask; };
        await p.StartProcessingAsync(stop);
        try { await Task.Delay(Timeout.Infinite, stop); } catch (OperationCanceledException) { }
        await p.StopProcessingAsync();
    }
}
