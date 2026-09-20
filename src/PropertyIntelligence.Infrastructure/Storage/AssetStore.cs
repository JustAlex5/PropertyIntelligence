using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Assets;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Infrastructure.Persistence;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Storage;

public sealed class AssetStore(
    PropertyIntelligenceDbContext db,
    IObjectStorage storage,
    IClock clock) : IAssetStore
{
    public async Task<Asset> CreateAsync(AssetWriteRequest request, Stream content, CancellationToken cancellationToken)
    {
        var custody = request.CustodyKind == AssetCustodyKind.Organization ? "org" : "case";
        var ownerId = request.OrganizationId ?? request.PropertyCaseId
            ?? throw new InvalidOperationException("Asset custody owner is required.");
        var key = $"{custody}/{ownerId:N}/{request.AssetId:N}";
        await using var hashing = new HashingReadStream(content);
        ObjectWriteResult written;
        try
        {
            written = await storage.PutAsync(key, hashing, request.ContentType, cancellationToken);
            hashing.CompleteHash();
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (written.ByteSize <= 0 || written.ByteSize != hashing.ByteCount)
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw new InvalidOperationException("Stored object size did not match the written stream.");
        }

        var now = clock.UtcNow;
        var entity = new AssetEntity
        {
            Id = request.AssetId,
            StorageKey = key,
            ContentType = request.ContentType,
            ByteSize = written.ByteSize,
            ContentHash = ContentHash.Sha256(hashing.Sha256Hex).ToString(),
            OriginalFileName = request.OriginalFileName,
            CreatedAt = now,
            CreatedByAccountId = request.CreatedByAccountId,
            CustodyKind = request.CustodyKind.ToString(),
            OrganizationId = request.OrganizationId,
            PropertyCaseId = request.PropertyCaseId,
            Purpose = request.Purpose.ToString()
        };

        db.Assets.Add(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            db.ChangeTracker.Clear();
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        var asset = ToDomain(entity);
        asset.EnsureValidCustody();
        return asset;
    }

    public async Task<Asset?> GetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var row = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == assetId, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Stream> OpenReadAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var row = await db.Assets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == assetId, cancellationToken)
            ?? throw new NotFoundException("AssetNotFound", "Asset was not found.");
        return await storage.OpenReadAsync(row.StorageKey, cancellationToken);
    }

    public async Task DeleteAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var row = await db.Assets.FirstOrDefaultAsync(x => x.Id == assetId, cancellationToken);
        if (row is null)
        {
            return;
        }

        var key = row.StorageKey;
        db.Assets.Remove(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }

        await storage.DeleteAsync(key, CancellationToken.None);
    }

    private static Asset ToDomain(AssetEntity row) =>
        new()
        {
            Id = row.Id,
            StorageKey = row.StorageKey,
            ContentType = row.ContentType,
            ByteSize = row.ByteSize,
            ContentHash = ParseHash(row.ContentHash),
            OriginalFileName = row.OriginalFileName,
            CreatedAt = row.CreatedAt,
            CreatedByAccountId = row.CreatedByAccountId,
            CustodyKind = Enum.Parse<AssetCustodyKind>(row.CustodyKind),
            OrganizationId = row.OrganizationId,
            PropertyCaseId = row.PropertyCaseId,
            Purpose = Enum.Parse<AssetPurpose>(row.Purpose)
        };

    private static ContentHash ParseHash(string value)
    {
        var parts = value.Split(':', 2);
        return parts.Length == 2 ? new ContentHash(parts[0], parts[1]) : ContentHash.Sha256(value);
    }
}

internal sealed class HashingReadStream(Stream inner) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public long ByteCount { get; private set; }
    public string Sha256Hex { get; private set; } = "";

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => inner.CanSeek ? inner.Length : throw new NotSupportedException();
    public override long Position
    {
        get => inner.CanSeek ? inner.Position : throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        if (read > 0)
        {
            _hash.AppendData(buffer, offset, read);
            ByteCount += read;
        }
        else
        {
            Complete();
        }

        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
        if (read > 0)
        {
            _hash.AppendData(buffer, offset, read);
            ByteCount += read;
        }
        else
        {
            Complete();
        }

        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        if (read > 0)
        {
            _hash.AppendData(buffer.Span[..read]);
            ByteCount += read;
        }
        else
        {
            Complete();
        }

        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Complete();
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }

    public override void Flush() => inner.Flush();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public void CompleteHash() => Complete();

    private void Complete()
    {
        if (Sha256Hex.Length > 0)
        {
            return;
        }

        Sha256Hex = Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
    }
}
