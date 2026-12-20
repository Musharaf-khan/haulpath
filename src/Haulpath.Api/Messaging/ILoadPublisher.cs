using Haulpath.Contracts;

namespace Haulpath.Api.Messaging;

public interface ILoadPublisher
{
    Task PublishAsync(LoadPosted msg, CancellationToken ct);
}

public sealed class PublishUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
