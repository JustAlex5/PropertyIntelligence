using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Authorization;
using PropertyIntelligence.Domain.Cases;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;

namespace PropertyIntelligence.Application.PropertyCases;

public sealed record CreatePropertyCaseCommand(
    string City,
    string Street,
    string HouseNumber,
    string SellerName,
    Guid? OrganizationId);

public sealed record PropertyCaseSummary(
    Guid Id,
    CaseStatus Status,
    PropertyAddress Address,
    ParcelRef? Parcel,
    Guid? PropertyId,
    Guid? ResolvedParcelSpatialEntityId,
    string SellerName,
    PartyKind SellerKind,
    int EvidenceCount,
    int FindingCount,
    Guid? LatestReportId);

public sealed class CreatePropertyCase(
    ICurrentActorAccessor actor,
    IPropertyCaseRepository repository,
    IOrganizationRepository organizations,
    ISecurityAudit audit,
    IClock clock)
{
    public async Task<PropertyCaseSummary> ExecuteAsync(CreatePropertyCaseCommand command, CancellationToken cancellationToken)
    {
        if (!actor.IsSet)
        {
            throw new NotFoundException("AccountNotFound", "Account was not found.");
        }

        Guid? ownerAccountId = actor.AccountId;
        Guid? ownerOrganizationId = null;
        if (command.OrganizationId is { } organizationId)
        {
            var membership = await organizations.GetCurrentMembershipAsync(organizationId, actor.AccountId, cancellationToken);
            if (membership is null)
            {
                throw new NotFoundException("OrganizationNotFound", "Organization was not found.");
            }

            if (!CaseAccessPolicy.CanCreateOrgOwnedCase(membership.Role))
            {
                throw new ForbiddenException("Forbidden", "The current account is not permitted to perform this action.");
            }

            ownerAccountId = null;
            ownerOrganizationId = organizationId;
        }

        var address = PropertyAddress.Create(command.City, command.Street, command.HouseNumber);
        var now = clock.UtcNow;
        var caseId = Guid.NewGuid();
        var seller = new CaseParty
        {
            Id = Guid.NewGuid(),
            PropertyCaseId = caseId,
            Role = PartyRole.Seller,
            Kind = PartyKind.Person,
            DisplayName = command.SellerName.Trim()
        };

        if (string.IsNullOrWhiteSpace(seller.DisplayName))
        {
            throw new ArgumentException("Seller name is required.", nameof(command));
        }

        var intake = new PropertyCaseIntake
        {
            Id = caseId,
            Status = CaseStatus.Open,
            Address = address,
            Seller = seller,
            AccessState = CaseAccessState.Active,
            OwnerAccountId = ownerAccountId,
            OwnerOrganizationId = ownerOrganizationId,
            CreatedByAccountId = actor.AccountId,
            CreatedAt = now,
            UpdatedAt = now
        };

        await repository.AddAsync(intake, cancellationToken);
        await audit.WriteAsync(new SecurityAuditEvent
        {
            Id = Guid.NewGuid(),
            At = now,
            ActorAccountId = actor.AccountId,
            Action = SecurityAuditAction.CaseCreated,
            PropertyCaseId = caseId,
            OrganizationId = ownerOrganizationId
        }, cancellationToken);
        return new PropertyCaseSummary(caseId, CaseStatus.Open, address, null, null, null, seller.DisplayName, seller.Kind, 0, 0, null);
    }
}

public sealed class ListPropertyCases(
    ICurrentActorAccessor actor,
    ICaseAccessRepository grants,
    IPropertyCaseRepository repository)
{
    public async Task<IReadOnlyList<PropertyCaseSummary>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsSet)
        {
            return [];
        }

        var ids = await grants.ListAccessibleCaseIdsAsync(actor.AccountId, cancellationToken);
        var items = new List<PropertyCaseSummary>(ids.Count);
        foreach (var id in ids)
        {
            items.Add(await SummarizeAsync(repository, id, cancellationToken));
        }

        return items;
    }

    internal static async Task<PropertyCaseSummary> SummarizeAsync(
        IPropertyCaseRepository repository,
        Guid id,
        CancellationToken cancellationToken)
    {
        var intake = await repository.GetIntakeAsync(id, cancellationToken)
            ?? throw new NotFoundException("CaseNotFound", "Property case was not found.");
        var evidenceCount = await repository.CountEvidenceAsync(id, cancellationToken);
        var findingCount = await repository.CountFindingsAsync(id, cancellationToken);
        var latestReportId = await repository.LatestReportIdAsync(id, cancellationToken);
        return new PropertyCaseSummary(
            intake.Id,
            intake.Status,
            intake.Address,
            intake.Parcel,
            intake.PropertyId,
            intake.ResolvedParcelSpatialEntityId,
            intake.Seller.DisplayName,
            intake.Seller.Kind,
            evidenceCount,
            findingCount,
            latestReportId);
    }
}

public sealed class GetPropertyCase(ICaseAccessEvaluator access, IPropertyCaseRepository repository)
{
    public async Task<PropertyCaseSummary> ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        await access.RequireAsync(id, CaseAction.Read, cancellationToken);
        return await ListPropertyCases.SummarizeAsync(repository, id, cancellationToken);
    }
}
