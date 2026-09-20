using System.Data;
using Microsoft.Extensions.Configuration;
using Npgsql;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;

namespace PropertyIntelligence.Infrastructure.Collections;

/// <summary>
/// Cross-process single-flight using PostgreSQL session-level advisory locks on a
/// dedicated unpooled connection. <c>pg_try_advisory_lock</c> decides leadership without
/// waiting; waiters then block in <c>pg_advisory_lock</c> with <c>lock_timeout</c>.
/// An EF transaction is never held across the provider HTTP call.
/// Explicit <c>pg_advisory_unlock</c> in Dispose; connection disposal is additional safety.
/// A lock is never returned to the pool while held (<c>Pooling=false</c>).
/// </summary>
public sealed class PostgresCollectionSingleFlight : ICollectionSingleFlight
{
    private readonly string _connectionString;
    private readonly int _lockTimeoutSeconds;

    public PostgresCollectionSingleFlight(IConfiguration configuration, KnowledgeFreshnessOptions options)
    {
        _connectionString = configuration.GetConnectionString("PropertyIntelligence")
            ?? "Host=localhost;Port=5432;Database=propertyintelligence;Username=pi;Password=pi";
        _lockTimeoutSeconds = Math.Max(1, options.SingleFlightLockTimeoutSeconds);
    }

    public async Task<ICollectionFlightLock> AcquireAsync(CollectionKey key, CancellationToken waitCancellationToken)
    {
        var (key1, key2) = key.ToAdvisoryLockKeys();
        var builder = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            Pooling = false
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        var lockHeld = false;
        try
        {
            await connection.OpenAsync(waitCancellationToken);
            await using (var timeout = connection.CreateCommand())
            {
                timeout.CommandText = $"SET lock_timeout = '{_lockTimeoutSeconds}s'";
                await timeout.ExecuteNonQueryAsync(waitCancellationToken);
            }

            var acquiredWithoutWaiting = await TryLockAsync(connection, key1, key2, waitCancellationToken);
            if (!acquiredWithoutWaiting)
            {
                await using var blocking = connection.CreateCommand();
                blocking.CommandText = "SELECT pg_advisory_lock(@k1, @k2)";
                blocking.Parameters.AddWithValue("k1", key1);
                blocking.Parameters.AddWithValue("k2", key2);
                blocking.CommandTimeout = _lockTimeoutSeconds + 5;
                await blocking.ExecuteNonQueryAsync(waitCancellationToken);
            }

            lockHeld = true;
            return new PostgresAdvisoryCollectionLock(connection, key, key1, key2, acquiredWithoutWaiting);
        }
        catch (PostgresException ex) when (ex.SqlState == "55P03")
        {
            await ReleaseAndDisposeAsync(connection, key1, key2, lockHeld);
            throw new UnprocessableException(
                "CollectionLockTimeout",
                "Timed out waiting for an in-flight collection of this source for this parcel.");
        }
        catch
        {
            await ReleaseAndDisposeAsync(connection, key1, key2, lockHeld);
            throw;
        }
    }

    private static async Task<bool> TryLockAsync(
        NpgsqlConnection connection,
        int key1,
        int key2,
        CancellationToken cancellationToken)
    {
        await using var tryLock = connection.CreateCommand();
        tryLock.CommandText = "SELECT pg_try_advisory_lock(@k1, @k2)";
        tryLock.Parameters.AddWithValue("k1", key1);
        tryLock.Parameters.AddWithValue("k2", key2);
        return (bool)(await tryLock.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("pg_try_advisory_lock returned null."));
    }

    private static async Task ReleaseAndDisposeAsync(NpgsqlConnection connection, int key1, int key2, bool lockHeld)
    {
        try
        {
            if (lockHeld && connection.State == ConnectionState.Open)
            {
                await using var unlock = connection.CreateCommand();
                unlock.CommandText = "SELECT pg_advisory_unlock(@k1, @k2)";
                unlock.Parameters.AddWithValue("k1", key1);
                unlock.Parameters.AddWithValue("k2", key2);
                unlock.CommandTimeout = 5;
                await unlock.ExecuteScalarAsync();
            }
        }
        catch
        {
            // Connection disposal still drops the backend session and releases session locks.
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}

internal sealed class PostgresAdvisoryCollectionLock(
    NpgsqlConnection connection,
    CollectionKey key,
    int key1,
    int key2,
    bool acquiredWithoutWaiting) : ICollectionFlightLock
{
    private int _disposed;

    public CollectionKey Key { get; } = key;
    public bool AcquiredWithoutWaiting { get; } = acquiredWithoutWaiting;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            if (connection.State == ConnectionState.Open)
            {
                await using var unlock = connection.CreateCommand();
                unlock.CommandText = "SELECT pg_advisory_unlock(@k1, @k2)";
                unlock.Parameters.AddWithValue("k1", key1);
                unlock.Parameters.AddWithValue("k2", key2);
                unlock.CommandTimeout = 5;
                await unlock.ExecuteScalarAsync();
            }
        }
        catch
        {
            // Closing the unpooled connection is the safety net.
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}
