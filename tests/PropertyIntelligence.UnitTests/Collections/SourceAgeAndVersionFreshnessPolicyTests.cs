using Microsoft.Extensions.Logging.Abstractions;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Knowledge;

namespace PropertyIntelligence.UnitTests.Collections;

public sealed class SourceAgeAndVersionFreshnessPolicyTests
{
    private static readonly DateTimeOffset Day1 = new(2026, 9, 19, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Missing_observation_is_not_reusable()
    {
        var decision = Policy(96).Evaluate(Input(null), Day1);
        Assert.Equal(KnowledgeFreshness.Missing, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.NoObservation, decision.Reason);
    }

    [Fact]
    public void Missing_max_age_is_not_reusable()
    {
        var observation = Success(Day1);
        var decision = Policy(maxAgeHours: null).Evaluate(Input(observation), Day1.AddHours(1));
        Assert.Equal(KnowledgeFreshness.Missing, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.MissingPolicy, decision.Reason);
    }

    [Fact]
    public void Successful_result_within_max_age_is_fresh()
    {
        var observation = Success(Day1);
        var decision = Policy(96).Evaluate(Input(observation), Day1.AddHours(48));
        Assert.Equal(KnowledgeFreshness.Fresh, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.SuccessfulResultWithinMaxAge, decision.Reason);
        Assert.Equal(Day1.AddHours(96), decision.ExpiresAt);
    }

    [Fact]
    public void Exact_ttl_boundary_is_stale()
    {
        var observation = Success(Day1);
        var atExpiry = Day1.AddHours(96);
        var policy = Policy(96);
        Assert.Equal(KnowledgeFreshness.Stale, policy.Evaluate(Input(observation), atExpiry).State);
        Assert.Equal(KnowledgeFreshness.Fresh, policy.Evaluate(Input(observation), atExpiry.AddTicks(-1)).State);
    }

    [Fact]
    public void Collector_version_change_is_stale()
    {
        var observation = Success(Day1, collectorVersion: "1.0");
        var decision = Policy(96).Evaluate(Input(observation, collectorVersion: "2.0"), Day1.AddHours(1));
        Assert.Equal(KnowledgeFreshness.Stale, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.CollectorVersionChanged, decision.Reason);
    }

    [Fact]
    public void Parser_version_change_is_stale()
    {
        var observation = Success(Day1, parserVersion: "1.0");
        var decision = Policy(96).Evaluate(Input(observation, parserVersion: "2.0"), Day1.AddHours(1));
        Assert.Equal(KnowledgeFreshness.Stale, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.ParserVersionChanged, decision.Reason);
    }

    [Fact]
    public void Failed_observation_is_never_fresh()
    {
        var failed = Success(Day1);
        failed = new SharedCollectionObservation
        {
            Id = failed.Id,
            SourceKey = failed.SourceKey,
            SpatialEntityId = failed.SpatialEntityId,
            Result = CollectionState.Failed,
            CollectedAt = failed.CollectedAt,
            CollectorId = failed.CollectorId,
            CollectorVersion = failed.CollectorVersion,
            ParserId = failed.ParserId,
            ParserVersion = failed.ParserVersion,
            PolicyId = failed.PolicyId,
            PolicyVersion = failed.PolicyVersion,
            CreatedAt = failed.CreatedAt
        };
        var decision = Policy(96).Evaluate(Input(failed), Day1.AddHours(1));
        Assert.Equal(KnowledgeFreshness.Missing, decision.State);
        Assert.Equal(KnowledgeFreshnessReason.PreviousFailed, decision.Reason);
    }

    [Fact]
    public void Collected_no_match_uses_the_same_age_clock()
    {
        var observation = Success(Day1);
        observation = new SharedCollectionObservation
        {
            Id = observation.Id,
            SourceKey = observation.SourceKey,
            SpatialEntityId = observation.SpatialEntityId,
            Result = CollectionState.CollectedNoMatch,
            CollectedAt = observation.CollectedAt,
            CollectorId = observation.CollectorId,
            CollectorVersion = observation.CollectorVersion,
            ParserId = observation.ParserId,
            ParserVersion = observation.ParserVersion,
            PolicyId = observation.PolicyId,
            PolicyVersion = observation.PolicyVersion,
            CreatedAt = observation.CreatedAt
        };
        var decision = Policy(96).Evaluate(Input(observation), Day1.AddHours(24));
        Assert.Equal(KnowledgeFreshness.Fresh, decision.State);
    }

    private static SourceAgeAndVersionFreshnessPolicy Policy(double? maxAgeHours)
    {
        var options = new KnowledgeFreshnessOptions
        {
            Sources =
            {
                [nameof(KnowledgeSourceKey.TelAvivIView2Layer772)] = new SourceFreshnessOptions
                {
                    MaxAgeHours = maxAgeHours
                }
            }
        };
        return new SourceAgeAndVersionFreshnessPolicy(options, NullLogger<SourceAgeAndVersionFreshnessPolicy>.Instance);
    }

    private static FreshnessEvaluationInput Input(
        SharedCollectionObservation? observation,
        string collectorVersion = "1.0",
        string parserVersion = "1.0") =>
        new(
            KnowledgeSourceKey.TelAvivIView2Layer772,
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            observation,
            KnowledgeSourceCatalog.TelAvivPermitCollectorId,
            collectorVersion,
            CollectPermitKnowledge.ParserId,
            parserVersion);

    private static SharedCollectionObservation Success(
        DateTimeOffset collectedAt,
        string collectorVersion = "1.0",
        string parserVersion = "1.0") =>
        new()
        {
            Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            SourceKey = KnowledgeSourceKey.TelAvivIView2Layer772,
            SpatialEntityId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Result = CollectionState.MatchFound,
            CollectedAt = collectedAt,
            CollectorId = KnowledgeSourceCatalog.TelAvivPermitCollectorId,
            CollectorVersion = collectorVersion,
            ParserId = CollectPermitKnowledge.ParserId,
            ParserVersion = parserVersion,
            PolicyId = "SourceAgeAndVersionPolicy",
            PolicyVersion = "1.0",
            CreatedAt = collectedAt
        };
}
