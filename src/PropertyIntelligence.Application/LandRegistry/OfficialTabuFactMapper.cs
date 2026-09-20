using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Facts;

namespace PropertyIntelligence.Application.LandRegistry;

public static class OfficialTabuFactMapper
{
    public static IReadOnlyList<Fact> ToAuthoritativeFacts(
        Guid propertyCaseId,
        Guid evidenceId,
        ParsedLandRegistryExtract parsed,
        DateTimeOffset assertedAt)
    {
        var facts = new List<Fact>
        {
            Fact.Official(
                propertyCaseId,
                FactType.ParcelIdentity,
                FactPayloadSerializer.Serialize(new ParcelIdentityPayload(
                    parsed.CadastralIdentity.Gush,
                    parsed.CadastralIdentity.Parcel,
                    parsed.CadastralIdentity.SubParcel)),
                evidenceId,
                assertedAt)
        };

        if (parsed.Unit.HasValue)
        {
            var unit = parsed.Unit.Value!;
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredUnitCharacteristics,
                FactPayloadSerializer.Serialize(new RegisteredUnitCharacteristicsPayload(
                    unit.AreaSquareMeters,
                    unit.FloorDescription,
                    unit.UnitDescription,
                    unit.CommonPropertyShare)),
                evidenceId,
                assertedAt));

            if (!string.IsNullOrWhiteSpace(unit.UnitDescription))
            {
                facts.Add(Fact.Official(
                    propertyCaseId,
                    FactType.PropertyDescription,
                    FactPayloadSerializer.Serialize(new PropertyDescriptionPayload(unit.UnitDescription)),
                    evidenceId,
                    assertedAt));
            }
        }

        if (parsed.Ownership.HasValue)
        {
            var ownership = parsed.Ownership.Value!;
            if (ownership.Share is null)
            {
                throw new UnprocessableException("ParseFailed", "The land-registry extract ownership share could not be parsed.");
            }

            var ownerDisplayName = ownership.Entries.Select(e => e.DisplayName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                ?? throw new UnprocessableException("ParseFailed", "The land-registry extract ownership section could not be parsed.");
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredOwnership,
                FactPayloadSerializer.Serialize(new RegisteredOwnershipPayload(
                    ownerDisplayName,
                    ownership.Share,
                    parsed.Unit.Value?.UnitDescription)),
                evidenceId,
                assertedAt));
        }

        AddMortgageFacts(facts, propertyCaseId, evidenceId, assertedAt, parsed.Mortgages);
        AddEasementFacts(facts, propertyCaseId, evidenceId, assertedAt, parsed.Easements);
        AddRemarkFacts(facts, propertyCaseId, evidenceId, assertedAt, parsed.Remarks);
        AddAbsenceIfParsedEmpty(facts, propertyCaseId, evidenceId, assertedAt, parsed.Mortgages.Status, Domain.EncumbranceKind.Mortgage);
        AddAbsenceIfParsedEmpty(facts, propertyCaseId, evidenceId, assertedAt, parsed.Restrictions.Status, Domain.EncumbranceKind.Restriction);
        AddAbsenceIfParsedEmpty(facts, propertyCaseId, evidenceId, assertedAt, parsed.Orders.Status, Domain.EncumbranceKind.CourtOrder);

        return facts;
    }

    private static void AddMortgageFacts(
        List<Fact> facts,
        Guid propertyCaseId,
        Guid evidenceId,
        DateTimeOffset assertedAt,
        ParsedSection<IReadOnlyList<ParsedMortgageRecord>> section)
    {
        if (!section.HasValue)
        {
            return;
        }

        foreach (var mortgage in section.Value!)
        {
            var amount = FormatAmount(mortgage.AmountText, mortgage.Currency);
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredEncumbrance,
                FactPayloadSerializer.Serialize(new RegisteredEncumbrancePayload(
                    Domain.EncumbranceKind.Mortgage,
                    mortgage.Rank,
                    mortgage.Nature,
                    null,
                    mortgage.Beneficiary,
                    mortgage.DeedReference,
                    amount,
                    mortgage.RegistrationDateText)),
                evidenceId,
                assertedAt));
        }
    }

    private static void AddEasementFacts(
        List<Fact> facts,
        Guid propertyCaseId,
        Guid evidenceId,
        DateTimeOffset assertedAt,
        ParsedSection<IReadOnlyList<ParsedEasementRecord>> section)
    {
        if (!section.HasValue)
        {
            return;
        }

        foreach (var easement in section.Value!)
        {
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredEasement,
                FactPayloadSerializer.Serialize(new RegisteredEasementPayload(
                    easement.DeedReference,
                    easement.RegistrationDateText,
                    easement.Nature,
                    easement.EasementNature,
                    easement.Description,
                    easement.ReferencedLocationText)),
                evidenceId,
                assertedAt));
        }
    }

    private static void AddRemarkFacts(
        List<Fact> facts,
        Guid propertyCaseId,
        Guid evidenceId,
        DateTimeOffset assertedAt,
        ParsedSection<IReadOnlyList<ParsedRemarkRecord>> section)
    {
        if (!section.HasValue)
        {
            return;
        }

        foreach (var remark in section.Value!)
        {
            facts.Add(Fact.Official(
                propertyCaseId,
                FactType.RegisteredRemark,
                FactPayloadSerializer.Serialize(new RegisteredRemarkPayload(
                    remark.DeedReference,
                    remark.RegistrationDateText,
                    remark.Nature,
                    remark.Beneficiary,
                    remark.Description)),
                evidenceId,
                assertedAt));
        }
    }

    private static string? FormatAmount(string? amount, string? currency)
    {
        if (string.IsNullOrWhiteSpace(amount))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(currency) ? amount : $"{amount} {currency}";
    }

    private static void AddAbsenceIfParsedEmpty(
        List<Fact> facts,
        Guid propertyCaseId,
        Guid evidenceId,
        DateTimeOffset assertedAt,
        ParsedSectionStatus status,
        Domain.EncumbranceKind kind)
    {
        if (status != ParsedSectionStatus.ParsedEmpty)
        {
            return;
        }

        facts.Add(Fact.Official(
            propertyCaseId,
            FactType.EncumbranceAbsenceInExtract,
            FactPayloadSerializer.Serialize(new EncumbranceAbsencePayload(kind)),
            evidenceId,
            assertedAt));
    }
}
