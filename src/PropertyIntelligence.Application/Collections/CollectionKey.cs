using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Domain;

namespace PropertyIntelligence.Application.Collections;

/// <summary>
/// Deterministic identity of one logical shared collection.
/// Advisory lock keys are SHA-256(UTF-8(Canonical)) bytes 0–7 as two big-endian int32s.
/// Collisions in a 2^64 space are treated as acceptable for this slice; different parcels and
/// sources hash independently so they do not share a lock.
/// </summary>
public readonly record struct CollectionKey(
    Guid SpatialEntityId,
    KnowledgeSourceKey SourceKey,
    string CollectorId,
    string CollectorVersion,
    string ParserId,
    string ParserVersion)
{
    public const string KeyNamespace = "pi-collection-flight";

    public string Canonical =>
        $"{KeyNamespace}|{SpatialEntityId:D}|{SourceKey}|{CollectorId}|{CollectorVersion}|{ParserId}|{ParserVersion}";

    public (int Key1, int Key2) ToAdvisoryLockKeys()
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Canonical));
        var key1 = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(0, 4));
        var key2 = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(4, 4));
        return (key1, key2);
    }

    public static CollectionKey From(SharedSourceIdentities identities, Guid spatialEntityId) =>
        new(
            spatialEntityId,
            identities.SourceKey,
            identities.CollectorId,
            identities.CollectorVersion,
            identities.ParserId,
            identities.ParserVersion);
}
