using Microsoft.Extensions.Options;

namespace PropertyIntelligence.Infrastructure.Storage;

public sealed class ObjectStorageOptions
{
    public const string SectionName = "ObjectStorage";

    public string Provider { get; set; } = "Local";
    public string LocalRoot { get; set; } = "data/object-storage";
    public int LogoMaxBytes { get; set; } = 2 * 1024 * 1024;
    public int PdfMaxBytes { get; set; } = 20 * 1024 * 1024;
}

public sealed class LocalFileObjectStorage(IOptions<ObjectStorageOptions> options) : IObjectStorage
{
    public async Task<ObjectWriteResult> PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        _ = contentType;
        var path = ResolveExistingRootPath(key, createDirectory: true);
        var temp = path + ".tmp";
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                await content.CopyToAsync(file, cancellationToken);
                await file.FlushAsync(cancellationToken);
            }

            var size = new FileInfo(temp).Length;
            File.Move(temp, path, overwrite: false);
            return new ObjectWriteResult(size);
        }
        catch
        {
            TryDelete(temp);
            if (File.Exists(path))
            {
                TryDelete(path);
            }

            throw;
        }
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolveExistingRootPath(key, createDirectory: false);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Stored object was not found.", key);
        }

        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous);
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(File.Exists(ResolveExistingRootPath(key, createDirectory: false)));
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TryDelete(ResolveExistingRootPath(key, createDirectory: false));
        return Task.CompletedTask;
    }

    internal string ResolveExistingRootPath(string key, bool createDirectory)
    {
        var root = Path.GetFullPath(options.Value.LocalRoot);
        Directory.CreateDirectory(root);
        if (string.IsNullOrWhiteSpace(key)
            || key.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(key)
            || key.Contains(':')
            || key.Contains('\\'))
        {
            throw new ArgumentException("Storage key is invalid.");
        }

        var relative = key.Replace('/', Path.DirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(root, relative));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("Storage key is invalid.");
        }

        if (createDirectory)
        {
            var directory = Path.GetDirectoryName(combined);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        return combined;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }
}
