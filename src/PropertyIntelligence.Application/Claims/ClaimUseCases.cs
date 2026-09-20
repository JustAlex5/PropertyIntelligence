using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Claims;

namespace PropertyIntelligence.Application.Claims;

public sealed record CreateClaimCommand(
    Guid PropertyCaseId,
    string ClaimType,
    string Statement,
    string? SubjectHint,
    string? AssertedBy);

public sealed record ClaimListItem(
    Guid Id,
    string ClaimType,
    string Statement,
    string? SubjectHint,
    string AssertedBy,
    DateTimeOffset RecordedAt,
    ClaimAssessmentListItem? Assessment);

public sealed record ClaimAssessmentListItem(
    Guid Id,
    string Status,
    string RuleId,
    string RuleVersion,
    Domain.Findings.FindingExplanation Explanation);

public sealed class CreateClaim
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;
    private readonly IClock _clock;

    public CreateClaim(ICaseAccessEvaluator access, IPropertyCaseRepository repository, IClock clock)
    {
        _access = access;
        _repository = repository;
        _clock = clock;
    }

    public async Task<Claim> ExecuteAsync(CreateClaimCommand command, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(command.PropertyCaseId, CaseAction.Modify, cancellationToken);
        _ = await _repository.GetIntakeAsync(command.PropertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");

        if (string.IsNullOrWhiteSpace(command.Statement))
        {
            throw new ArgumentException("statement is required.");
        }

        if (!Enum.TryParse<ClaimType>(command.ClaimType, ignoreCase: true, out var type))
        {
            throw new ArgumentException("claimType is not supported.");
        }

        var assertedBy = ClaimAssertedBy.Seller;
        if (!string.IsNullOrWhiteSpace(command.AssertedBy)
            && !Enum.TryParse(command.AssertedBy, ignoreCase: true, out assertedBy))
        {
            throw new ArgumentException("assertedBy is not supported.");
        }

        var claim = new Claim
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = command.PropertyCaseId,
            ClaimType = type,
            Statement = command.Statement.Trim(),
            SubjectHint = string.IsNullOrWhiteSpace(command.SubjectHint) ? null : command.SubjectHint.Trim(),
            AssertedBy = assertedBy,
            RecordedAt = _clock.UtcNow
        };
        await _repository.AddClaimAsync(claim, cancellationToken);
        return claim;
    }
}

public sealed class GetClaims
{
    private readonly ICaseAccessEvaluator _access;
    private readonly IPropertyCaseRepository _repository;

    public GetClaims(ICaseAccessEvaluator access, IPropertyCaseRepository repository)
    {
        _access = access;
        _repository = repository;
    }

    public async Task<IReadOnlyList<ClaimListItem>> ExecuteAsync(Guid propertyCaseId, CancellationToken cancellationToken)
    {
        await _access.RequireAsync(propertyCaseId, CaseAction.Read, cancellationToken);
        _ = await _repository.GetIntakeAsync(propertyCaseId, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var claims = await _repository.GetClaimsAsync(propertyCaseId, cancellationToken);
        var assessments = (await _repository.GetClaimAssessmentsAsync(propertyCaseId, cancellationToken))
            .GroupBy(a => a.ClaimId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.CreatedAt).First());

        return claims.Select(c => new ClaimListItem(
            c.Id,
            c.ClaimType.ToString(),
            c.Statement,
            c.SubjectHint,
            c.AssertedBy.ToString(),
            c.RecordedAt,
            assessments.TryGetValue(c.Id, out var assessment)
                ? new ClaimAssessmentListItem(
                    assessment.Id,
                    assessment.Status.ToString(),
                    assessment.RuleId,
                    assessment.RuleVersion,
                    assessment.Explanation)
                : null)).ToArray();
    }
}
