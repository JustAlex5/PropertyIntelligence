using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Infrastructure.Collectors.Permits;
using PropertyIntelligence.Infrastructure.Collectors.Planning;
using PropertyIntelligence.Infrastructure.Collectors.UrbanRenewal;

namespace PropertyIntelligence.IntegrationTests;

internal sealed class MutableClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);
}

internal sealed class SwitchablePermitCollector : IMunicipalPermitCollector
{
    private int _calls;
    private int _inFlight;
    private int _peak;

    public IMunicipalPermitCollector Inner { get; set; } = new EmptyMunicipalPermitCollector();
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;
    public int CallCount => _calls;
    public int PeakConcurrency => _peak;

    public void Reset()
    {
        _calls = 0;
        _inFlight = 0;
        _peak = 0;
        Delay = TimeSpan.Zero;
        Inner = new EmptyMunicipalPermitCollector();
    }

    public async Task<IReadOnlyList<MunicipalPermitDraft>> FindPermitsIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var inflight = Interlocked.Increment(ref _inFlight);
        InterlockedMax(ref _peak, inflight);
        try
        {
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            return await Inner.FindPermitsIntersectingAsync(parcelPolygonWkt, srid, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    internal static void InterlockedMax(ref int location, int value)
    {
        var current = Volatile.Read(ref location);
        while (value > current)
        {
            var prev = Interlocked.CompareExchange(ref location, value, current);
            if (prev == current)
            {
                return;
            }

            current = prev;
        }
    }
}

internal sealed class DelayedPlanningCollector(IPlanningFeatureCollector inner) : IPlanningFeatureCollector
{
    private int _calls;
    private int _inFlight;
    private int _peak;

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;
    public int CallCount => _calls;
    public int PeakConcurrency => _peak;

    public void Reset()
    {
        _calls = 0;
        _inFlight = 0;
        _peak = 0;
        Delay = TimeSpan.Zero;
    }

    public async Task<IReadOnlyList<PlanningFeatureDraft>> FindPlansIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var inflight = Interlocked.Increment(ref _inFlight);
        SwitchablePermitCollector.InterlockedMax(ref _peak, inflight);
        try
        {
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            return await inner.FindPlansIntersectingAsync(parcelPolygonWkt, srid, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}

internal sealed class DelayedUrbanRenewalProvider(IUrbanRenewalComplexProvider inner) : IUrbanRenewalComplexProvider
{
    private int _calls;
    private int _inFlight;
    private int _peak;

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;
    public int CallCount => _calls;
    public int PeakConcurrency => _peak;

    public void Reset()
    {
        _calls = 0;
        _inFlight = 0;
        _peak = 0;
        Delay = TimeSpan.Zero;
    }

    public async Task<IReadOnlyList<UrbanRenewalComplexDraft>> FindDeclaredComplexesIntersectingAsync(
        string parcelPolygonWkt,
        int srid,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var inflight = Interlocked.Increment(ref _inFlight);
        SwitchablePermitCollector.InterlockedMax(ref _peak, inflight);
        try
        {
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            return await inner.FindDeclaredComplexesIntersectingAsync(parcelPolygonWkt, srid, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}
