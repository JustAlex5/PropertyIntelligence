using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;

namespace PropertyIntelligence.UnitTests.Collections;

public sealed class CollectionKeyTests
{
    [Fact]
    public void Canonical_and_advisory_keys_are_deterministic_and_parcel_source_independent()
    {
        var parcelA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var parcelB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var permitsA = new CollectionKey(
            parcelA,
            KnowledgeSourceKey.TelAvivIView2Layer772,
            "TelAvivIView2Layer772Collector",
            "1.0",
            "TelAvivIView2Layer772Parser",
            "1.0");
        var permitsAAgain = new CollectionKey(
            parcelA,
            KnowledgeSourceKey.TelAvivIView2Layer772,
            "TelAvivIView2Layer772Collector",
            "1.0",
            "TelAvivIView2Layer772Parser",
            "1.0");
        var permitsB = permitsA with { SpatialEntityId = parcelB };
        var xplanA = permitsA with { SourceKey = KnowledgeSourceKey.XplanLayer1, CollectorId = "XplanLayer1Collector", ParserId = "XplanLayer1Parser" };

        Assert.Equal(permitsA.Canonical, permitsAAgain.Canonical);
        Assert.Equal(permitsA.ToAdvisoryLockKeys(), permitsAAgain.ToAdvisoryLockKeys());
        Assert.StartsWith("pi-collection-flight|aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa|TelAvivIView2Layer772|", permitsA.Canonical, StringComparison.Ordinal);
        Assert.NotEqual(permitsA.ToAdvisoryLockKeys(), permitsB.ToAdvisoryLockKeys());
        Assert.NotEqual(permitsA.ToAdvisoryLockKeys(), xplanA.ToAdvisoryLockKeys());
    }
}
