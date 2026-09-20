namespace PropertyIntelligence.Infrastructure.Storage;

public sealed record ObjectWriteResult(long ByteSize);

public interface IObjectStorage
{
    Task<ObjectWriteResult> PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
