using Microsoft.Extensions.Logging;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Knowledge;

namespace PropertyIntelligence.Application.Collections;

public sealed class SourceAgeAndVersionFreshnessPolicy : IPropertyKnowledgeFreshnessPolicy
{
    public const string Id = "SourceAgeAndVersionPolicy";
    public const string Version = "1.0";

    private readonly KnowledgeFreshnessOptions _options;
    private readonly ILogger<SourceAgeAndVersionFreshnessPolicy> _logger;

    public SourceAgeAndVersionFreshnessPolicy(
        KnowledgeFreshnessOptions options,
        ILogger<SourceAgeAndVersionFreshnessPolicy> logger)
    {
        _options = options;
        _logger = logger;
    }

    public string PolicyId => string.IsNullOrWhiteSpace(_options.PolicyId) ? Id : _options.PolicyId;
    public string PolicyVersion => string.IsNullOrWhiteSpace(_options.PolicyVersion) ? Version : _options.PolicyVersion;

    public KnowledgeFreshnessDecision Evaluate(FreshnessEvaluationInput input, DateTimeOffset now)
    {
        var observation = input.CurrentSuccessfulObservation;
        KnowledgeFreshnessDecision decision;
        if (observation is null)
        {
            decision = Missing(KnowledgeFreshnessReason.NoObservation, null);
        }
        else if (!observation.IsSuccessful || observation.Result == CollectionState.Failed)
        {
            decision = Missing(KnowledgeFreshnessReason.PreviousFailed, observation);
        }
        else if (!string.Equals(observation.CollectorVersion, input.CollectorVersion, StringComparison.Ordinal))
        {
            decision = Stale(KnowledgeFreshnessReason.CollectorVersionChanged, observation, null);
        }
        else if (!string.Equals(observation.ParserVersion, input.ParserVersion, StringComparison.Ordinal))
        {
            decision = Stale(KnowledgeFreshnessReason.ParserVersionChanged, observation, null);
        }
        else
        {
            var maxAge = ResolveMaxAge(input.SourceKey);
            if (maxAge is null)
            {
                decision = Missing(KnowledgeFreshnessReason.MissingPolicy, observation);
            }
            else
            {
                var expiresAt = observation.CollectedAt + maxAge.Value;
                decision = now >= expiresAt
                    ? Stale(KnowledgeFreshnessReason.SuccessfulResultExpired, observation, expiresAt)
                    : new KnowledgeFreshnessDecision(
                        KnowledgeFreshness.Fresh,
                        KnowledgeFreshnessReason.SuccessfulResultWithinMaxAge,
                        observation.CollectedAt,
                        expiresAt,
                        PolicyId,
                        PolicyVersion,
                        observation.Id);
            }
        }

        _logger.LogInformation(
            "Property knowledge freshness evaluated. Source={Source} SpatialEntityId={SpatialEntityId} State={State} ObservationId={ObservationId} CollectedAt={CollectedAt} PolicyId={PolicyId} PolicyVersion={PolicyVersion} Reason={Reason}",
            input.SourceKey,
            input.ParcelSpatialEntityId,
            decision.State,
            decision.ObservationId,
            decision.LastSuccessfulCollectedAt,
            decision.PolicyId,
            decision.PolicyVersion,
            decision.Reason);
        return decision;
    }

    public TimeSpan? ResolveMaxAge(KnowledgeSourceKey source)
    {
        if (!_options.Sources.TryGetValue(source.ToString(), out var sourceOptions)
            || sourceOptions.MaxAgeHours is null
            || sourceOptions.MaxAgeHours <= 0)
        {
            return null;
        }

        return TimeSpan.FromHours(sourceOptions.MaxAgeHours.Value);
    }

    public (string CollectorId, string CollectorVersion, string ParserId, string ParserVersion) ResolveIdentities(
        KnowledgeSourceKey source,
        string collectorId,
        string collectorVersion,
        string parserId,
        string parserVersion)
    {
        if (!_options.Sources.TryGetValue(source.ToString(), out var configured))
        {
            return (collectorId, collectorVersion, parserId, parserVersion);
        }

        return (
            string.IsNullOrWhiteSpace(configured.CollectorId) ? collectorId : configured.CollectorId,
            string.IsNullOrWhiteSpace(configured.CollectorVersion) ? collectorVersion : configured.CollectorVersion,
            string.IsNullOrWhiteSpace(configured.ParserId) ? parserId : configured.ParserId,
            string.IsNullOrWhiteSpace(configured.ParserVersion) ? parserVersion : configured.ParserVersion);
    }

    private KnowledgeFreshnessDecision Missing(KnowledgeFreshnessReason reason, SharedCollectionObservation? observation) =>
        new(
            KnowledgeFreshness.Missing,
            reason,
            observation is { IsSuccessful: true } ? observation.CollectedAt : null,
            null,
            PolicyId,
            PolicyVersion,
            observation?.Id);

    private KnowledgeFreshnessDecision Stale(
        KnowledgeFreshnessReason reason,
        SharedCollectionObservation observation,
        DateTimeOffset? expiresAt) =>
        new(
            KnowledgeFreshness.Stale,
            reason,
            observation.CollectedAt,
            expiresAt,
            PolicyId,
            PolicyVersion,
            observation.Id);
}
