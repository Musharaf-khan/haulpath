using Azure.Messaging.ServiceBus;

// Moves every dead-lettered message on `load-posted` back to the main queue.
var cs = Environment.GetEnvironmentVariable("SERVICEBUS_CONNECTION_STRING")
    ?? throw new InvalidOperationException("Set SERVICEBUS_CONNECTION_STRING");
await using var client = new ServiceBusClient(cs);
await using var rx = client.CreateReceiver("load-posted", new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
await using var tx = client.CreateSender("load-posted");
var n = 0;
while (true)
{
    var m = await rx.ReceiveMessageAsync(TimeSpan.FromSeconds(3));
    if (m is null) break;
    await tx.SendMessageAsync(new ServiceBusMessage(m) { MessageId = m.MessageId });
    await rx.CompleteMessageAsync(m);
    n++;
}
Console.WriteLine($"replayed {n}");
