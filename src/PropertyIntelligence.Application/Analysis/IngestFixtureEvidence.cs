using System.Security.Cryptography;
using System.Text;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Evidence;

namespace PropertyIntelligence.Application.Analysis;

public sealed record IngestFixtureCommand(Guid PropertyCaseId, string FixtureId);

public sealed record EvidenceMetadataDto(
    Guid Id,
    string SourceName,
    AuthorityClass AuthorityClass,
    SourceChannel Channel,
    string ContentHash,
    DateTimeOffset RetrievedAt);

public sealed class IngestFixtureEvidence
{
    public const string ParserIdPending = "MockTabuParser";

    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;
    private readonly IFixtureCatalog _fixtures;
    private readonly IClock _clock;

    public IngestFixtureEvidence(
        ICaseAccessEvaluator access,
        IPropertyCaseRepository repository,
        IFixtureCatalog fixtures,
        IClock clock)
    {
        _access = access;
        _repository = repository;
        _fixtures = fixtures;
        _clock = clock;
    }

    public async Task<EvidenceMetadataDto> ExecuteAsync(IngestFixtureCommand command, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(command.PropertyCaseId, CaseAction.Modify, cancellationToken);
        var intake = await _repository.GetIntakeAsync(command.PropertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        if (!_fixtures.TryGet(command.FixtureId, out var fixture))
        {
            throw new NotFoundException("FixtureNotFound", $"Unknown fixture '{command.FixtureId}'.");
        }

        if (await _repository.HasFixtureAsync(intake.Id, fixture.FixtureId, cancellationToken))
        {
            throw new ConflictException("DuplicateFixture", "This fixture is already attached to the case.");
        }

        var now = _clock.UtcNow;
        var hash = ContentHash.Sha256(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fixture.Json))));
        var sourceId = Guid.NewGuid();
        var evidenceId = Guid.NewGuid();
        var source = new SourceRecord
        {
            Id = sourceId,
            PropertyCaseId = intake.Id,
            Kind = SourceKind.LandRegistry,
            Channel = SourceChannel.UserProvided,
            AuthorityClass = AuthorityClass.OfficialRegistry,
            Name = "Israel Land Registry extract",
            Locator = new SourceLocator(fixture.Locator),
            RetrievedAt = now
        };
        var evidence = new EvidenceRecord
        {
            Id = evidenceId,
            PropertyCaseId = intake.Id,
            SourceId = sourceId,
            ContentType = EvidenceContentType.Json,
            ContentHash = hash,
            RawPayloadJson = fixture.Json,
            ParserId = ParserIdPending,
            ParserVersion = null,
            RetrievedAt = now,
            Source = source
        };

        await _repository.AddEvidenceAsync(source, evidence, cancellationToken);
        return new EvidenceMetadataDto(evidenceId, source.Name, source.AuthorityClass, source.Channel, hash.ToString(), now);
    }
}
