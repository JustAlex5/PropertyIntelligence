using System.Text.Json;
using System.Text.Json.Serialization;
using PropertyIntelligence.Domain.Claims;
using PropertyIntelligence.Domain.Evidence;
using PropertyIntelligence.Domain.Facts;
using PropertyIntelligence.Domain.Findings;
using PropertyIntelligence.Domain.Findings.Rules;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Domain.Parties;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Domain.Reports;

public sealed class ReportSnapshotBuilder
{
    public const string SchemaVersion10 = "1.0";
    public const string SchemaVersion11 = "1.1";
    public const string SchemaVersion12 = "1.2";
    public const string SchemaVersion13 = "1.3";
    public const string SchemaVersion14 = "1.4";
    public const string SchemaVersion15 = "1.5";

    public ReportSnapshot Build(ReportBuildInput input)
    {
        if (input.ReportType == ReportType.Discovery)
        {
            return BuildDiscovery(input);
        }

        var ownershipFact = input.Facts.FirstOrDefault(f => f.Type == FactType.RegisteredOwnership);
        var ownership = ownershipFact is null ? null : ownershipFact.Payload<RegisteredOwnershipPayload>();
        var parcelFact = input.Facts.FirstOrDefault(f => f.Type == FactType.ParcelIdentity);
        var parcel = parcelFact is null ? null : parcelFact.Payload<ParcelIdentityPayload>();
        var descriptionFact = input.Facts.FirstOrDefault(f => f.Type == FactType.PropertyDescription);
        var description = descriptionFact is null ? null : descriptionFact.Payload<PropertyDescriptionPayload>();
        var unitFact = input.Facts.FirstOrDefault(f => f.Type == FactType.RegisteredUnitCharacteristics);
        var unit = unitFact is null ? null : unitFact.Payload<RegisteredUnitCharacteristicsPayload>();

        var encumbranceFacts = input.Facts.Where(f => f.Type == FactType.RegisteredEncumbrance).ToArray();
        var easementFacts = input.Facts.Where(f => f.Type == FactType.RegisteredEasement).ToArray();
        var remarkFacts = input.Facts.Where(f => f.Type == FactType.RegisteredRemark).ToArray();
        var absenceFacts = input.Facts.Where(f => f.Type == FactType.EncumbranceAbsenceInExtract).ToArray();
        var coverage = ReportCoverageComposer.Compose(
            input.Evidence,
            input.Facts,
            input.CollectionRuns,
            input.LandRegistrySectionCoverage);

        var customerReview = input.Findings
            .Where(f => f.Severity == FindingSeverity.ReviewRequired && CustomerReportCopy.IncludeInCustomerReview(f.Code))
            .Select(ToCustomerReviewItem)
            .ToArray();
        var reviewItems = input.Findings
            .Where(f => f.Severity == FindingSeverity.ReviewRequired)
            .Select(ToReviewItem)
            .ToArray();

        var sellerComparison = SellerComparison(input, ownershipFinding: input.Findings
            .FirstOrDefault(f => f.Code is FindingCode.SellerMatchesRegisteredOwner or FindingCode.SellerDoesNotMatchRegisteredOwner));
        var ownershipFindingCodes = input.Findings
            .Where(f => f.Code is FindingCode.SellerMatchesRegisteredOwner or FindingCode.SellerDoesNotMatchRegisteredOwner)
            .Select(f => new ReportFindingRef(f.Code.ToString(), f.Severity.ToString()))
            .ToArray();

        var includePlanning = HasPlanningCollection(input);
        var includeUrbanRenewalAndPermits = HasPhase3Collection(input);
        var identityVerified = parcel is not null;
        var landRegistryReviewed = input.Evidence.Any(e => e.Source.Kind == SourceKind.LandRegistry);
        var sections = new List<object>
        {
            new
            {
                id = "summary",
                title = CustomerReportCopy.SummaryHeading,
                identityVerified,
                landRegistryReviewed,
                planningCollected = includePlanning,
                reviewRequiredCount = customerReview.Length,
                bullets = SummaryBullets(
                    identityVerified,
                    landRegistryReviewed,
                    includePlanning,
                    customerReview.Length,
                    coverage.Any(c => CustomerReportCopy.IsIncompleteCoverageState(c.State.ToString()))),
                noClearanceWording = CustomerReportCopy.NoClearance
            },
            new
            {
                id = "propertyIdentification",
                intakeAddress = new
                {
                    city = input.Address.City,
                    street = input.Address.Street,
                    houseNumber = input.Address.HouseNumber,
                    country = input.Address.Country
                },
                apartmentNumber = (string?)null,
                apartmentNumberPresented = false,
                apartmentNumberNote = CustomerReportCopy.ApartmentNumberNotInIntake,
                parcel = parcel is null || parcelFact is null
                    ? null
                    : new
                    {
                        block = parcel.Block,
                        parcel = parcel.Parcel,
                        subParcel = parcel.SubParcel,
                        origin = FactOrigin.OfficialRecord.ToString(),
                        evidenceId = parcelFact.EvidenceIds.FirstOrDefault()
                    },
                description = description is null || descriptionFact is null
                    ? null
                    : new { text = description.Text, evidenceId = descriptionFact.EvidenceIds.FirstOrDefault() },
                registeredUnit = unit is null || unitFact is null
                    ? null
                    : new
                    {
                        unitDescription = unit.UnitDescription,
                        areaSquareMeters = unit.AreaSquareMeters,
                        floorDescription = unit.FloorDescription,
                        commonPropertyShare = unit.CommonPropertyShare is null
                            ? null
                            : new { numerator = unit.CommonPropertyShare.Numerator, denominator = unit.CommonPropertyShare.Denominator },
                        evidenceId = unitFact.EvidenceIds.FirstOrDefault()
                    }
            },
            new
            {
                id = "ownership",
                registered = ownership is null || ownershipFact is null
                    ? null
                    : new
                    {
                        ownerDisplayName = RegisteredOwnerDisplay.ForCustomer(ownership.OwnerDisplayName),
                        ownerDisplayNameAsParsed = ownership.OwnerDisplayName,
                        share = new { numerator = ownership.Share.Numerator, denominator = ownership.Share.Denominator },
                        shareLabel = CustomerReportCopy.OwnershipShareLabel,
                        evidenceId = ownershipFact.EvidenceIds.FirstOrDefault(),
                        factId = ownershipFact.Id
                    },
                commonPropertyShare = unit?.CommonPropertyShare is null
                    ? null
                    : new
                    {
                        numerator = unit.CommonPropertyShare.Numerator,
                        denominator = unit.CommonPropertyShare.Denominator,
                        label = CustomerReportCopy.CommonShareLabel
                    },
                shareDistinction = CustomerReportCopy.ShareDistinction,
                seller = new
                {
                    name = SellerIdentity.IsEvaluable(input.Seller?.DisplayName) ? input.Seller!.DisplayName : null,
                    provided = SellerIdentity.IsProvided(input.Seller?.DisplayName),
                    evaluable = SellerIdentity.IsEvaluable(input.Seller?.DisplayName)
                },
                sellerComparison,
                findings = ownershipFindingCodes
            },
            new
            {
                id = "encumbrances",
                items = encumbranceFacts.Select(f =>
                {
                    var p = f.Payload<RegisteredEncumbrancePayload>();
                    var codes = input.Findings
                        .Where(fn => fn.FactIds.Contains(f.Id) && fn.Code is FindingCode.RegisteredMortgageFound or FindingCode.CautionNoteFound)
                        .Select(fn => fn.Code.ToString())
                        .ToArray();
                    return new
                    {
                        kind = p.Kind.ToString(),
                        rank = p.Rank,
                        legalBasis = p.LegalBasis,
                        beneficiary = p.Beneficiary,
                        deedReference = p.DeedReference,
                        amountText = p.AmountText,
                        registrationDateText = p.RegistrationDateText,
                        factId = f.Id,
                        evidenceId = f.EvidenceIds.FirstOrDefault(),
                        findingCodes = codes
                    };
                }).ToArray(),
                absentInThisExtract = absenceFacts.Select(f =>
                {
                    var p = f.Payload<EncumbranceAbsencePayload>();
                    return new { kind = p.Kind.ToString(), factId = f.Id };
                }).ToArray(),
                coverage = coverage.Where(c => c.Id.StartsWith("tabu.", StringComparison.Ordinal)).Select(CoverageJson).ToArray(),
                easements = easementFacts.Select(f =>
                {
                    var p = f.Payload<RegisteredEasementPayload>();
                    return new
                    {
                        deedReference = p.DeedReference,
                        registrationDateText = p.RegistrationDateText,
                        nature = p.Nature,
                        easementNature = p.EasementNature,
                        description = p.Description,
                        referencedLocationText = p.ReferencedLocationText,
                        factId = f.Id,
                        evidenceId = f.EvidenceIds.FirstOrDefault()
                    };
                }).ToArray(),
                remarks = remarkFacts.Select(f =>
                {
                    var p = f.Payload<RegisteredRemarkPayload>();
                    return new
                    {
                        deedReference = p.DeedReference,
                        registrationDateText = p.RegistrationDateText,
                        nature = p.Nature,
                        beneficiary = p.Beneficiary,
                        description = p.Description,
                        factId = f.Id,
                        evidenceId = f.EvidenceIds.FirstOrDefault()
                    };
                }).ToArray(),
                emptyImpliesAbsence = false,
                customerHeading = CustomerReportCopy.RegistryHeading
            }
        };

        sections.Add(new
        {
            id = "coverage",
            title = CustomerReportCopy.CoverageHeading,
            items = coverage.Select(CoverageJson).ToArray()
        });

        if (includePlanning)
        {
            sections.Add(BuildPlanningSection(input));
        }

        if (includeUrbanRenewalAndPermits)
        {
            sections.Add(BuildUrbanRenewalAndPermitsSection(input));
        }

        sections.Add(new
        {
            id = "itemsRequiringReview",
            title = CustomerReportCopy.ReviewHeading,
            items = reviewItems,
            customerItems = customerReview,
            emptyWording = customerReview.Length == 0
                ? CustomerReportCopy.FindingsSummary(
                    0,
                    coverage.Any(c => CustomerReportCopy.IsIncompleteCoverageState(c.State.ToString())))
                : null,
            noClearanceWording = CustomerReportCopy.NoClearance
        });
        sections.Add(new
        {
            id = "sourcesAndMethodology",
            title = CustomerReportCopy.SourcesHeading,
            items = MethodologyItems(input.Evidence)
        });
        sections.Add(new
        {
            id = "sourcesAndEvidence",
            items = input.Evidence.Select(e => new
            {
                evidenceId = e.Id,
                sourceName = e.Source.Name,
                kind = e.Source.Kind.ToString(),
                channel = e.Source.Channel.ToString(),
                authorityClass = e.Source.AuthorityClass.ToString(),
                locator = e.Source.Locator?.Value,
                retrievedAt = e.RetrievedAt,
                contentHash = e.ContentHash.ToString(),
                parserId = e.ParserId,
                parserVersion = e.ParserVersion
            }).ToArray()
        });

        return new ReportSnapshot
        {
            Id = input.ReportId,
            PropertyCaseId = input.PropertyCaseId,
            GeneratedAt = input.GeneratedAt,
            SchemaVersion = SchemaVersion14,
            RuleSetVersion = FindingRuleSet.Version,
            Disclaimer = new ReportDisclaimer(
                "NotALegalOpinion",
                "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice.",
                CustomerReportCopy.DisclaimerCustomer),
            Sections = sections
        };
    }

    private ReportSnapshot BuildDiscovery(ReportBuildInput input)
    {
        var facts = DiscoveryProjection.PublicFacts(input.Facts);
        var evidence = DiscoveryProjection.PublicEvidence(input.Evidence);
        var findings = DiscoveryProjection.PublicFindings(input.Findings);
        var publicInput = input with { Facts = facts, Evidence = evidence, Findings = findings };
        var coverage = ReportCoverageComposer.ComposeDiscovery(
            evidence,
            facts,
            input.CollectionRuns,
            input.ResolvedParcel is not null);
        var customerReview = findings
            .Where(f => f.Severity == FindingSeverity.ReviewRequired && CustomerReportCopy.IncludeInCustomerReview(f.Code))
            .Select(ToCustomerReviewItem)
            .ToArray();
        var reviewItems = findings
            .Where(f => f.Severity == FindingSeverity.ReviewRequired)
            .Select(ToReviewItem)
            .ToArray();
        var cadastral = CadastralParcelFromEntity(input.ResolvedParcel);
        var includePlanning = HasPlanningCollection(publicInput);
        var identityVerified = cadastral is not null;
        var sections = new List<object>
        {
            new
            {
                id = "summary",
                title = CustomerReportCopy.SummaryHeading,
                identityVerified,
                landRegistryReviewed = false,
                planningCollected = includePlanning,
                reviewRequiredCount = customerReview.Length,
                bullets = DiscoverySummaryBullets(identityVerified, includePlanning, coverage),
                noClearanceWording = customerReview.Length == 0 ? CustomerReportCopy.NoClearance : null
            },
            new
            {
                id = "propertyIdentification",
                intakeAddress = new
                {
                    city = input.Address.City,
                    street = input.Address.Street,
                    houseNumber = input.Address.HouseNumber,
                    country = input.Address.Country
                },
                apartmentNumber = (string?)null,
                apartmentNumberPresented = false,
                cadastralParcel = cadastral,
                addressAssociation = "NotValidatedInThisSlice",
                description = (object?)null,
                registeredUnit = (object?)null
            }
        };
        if (includePlanning)
        {
            sections.Add(BuildPlanningSection(publicInput));
        }

        sections.Add(new { id = "coverage", title = CustomerReportCopy.CoverageCheckedHeading, items = coverage.Select(CoverageJson).ToArray() });
        sections.Add(new
        {
            id = "itemsRequiringReview",
            title = CustomerReportCopy.ReviewHeading,
            items = reviewItems,
            customerItems = customerReview,
            emptyWording = customerReview.Length == 0
                ? CustomerReportCopy.FindingsSummary(
                    0,
                    coverage.Any(c =>
                        c.Qualifier != CustomerReportCopy.TabuOutOfScopeQualifier
                        && CustomerReportCopy.IsIncompleteCoverageState(c.State.ToString())))
                : null,
            noClearanceWording = customerReview.Length == 0 ? CustomerReportCopy.NoClearance : null
        });
        sections.Add(new
        {
            id = "sourcesAndMethodology",
            title = CustomerReportCopy.SourcesHeading,
            items = MethodologyItems(evidence, discovery: true)
        });

        return new ReportSnapshot
        {
            Id = input.ReportId,
            PropertyCaseId = input.PropertyCaseId,
            GeneratedAt = input.GeneratedAt,
            SchemaVersion = SchemaVersion15,
            RuleSetVersion = FindingRuleSet.Version,
            ReportType = ReportType.Discovery,
            Disclaimer = new ReportDisclaimer(
                "NotALegalOpinion",
                "This report identifies matters for professional review. It does not state that a transaction is legally valid or invalid, and it is not a substitute for legal advice.",
                CustomerReportCopy.DisclaimerCustomer),
            Sections = sections
        };
    }

    private static string[] DiscoverySummaryBullets(
        bool identityVerified,
        bool planningCollected,
        IReadOnlyList<ReportCoverageItem> coverage)
    {
        var bullets = new List<string>
        {
            identityVerified ? "אומתה זהות חלקה קדסטרלית מול מקור רשמי." : "טרם אומתה זהות חלקה קדסטרלית.",
            planningCollected ? "נאסף מידע תכנוני ציבורי." : "מידע תכנוני טרם נאסף.",
            CustomerReportCopy.DiscoveryDueDiligenceBoundary
        };
        if (coverage.Any(c => c.Id != "tabu" && c.State == ReportCoverageState.NotCollected))
        {
            bullets.Add("חלק מהמקורות הציבוריים טרם נבדקו. מקור שלא נבדק אינו קובע היעדר פריט.");
        }

        return bullets.ToArray();
    }

    private static object? CadastralParcelFromEntity(SpatialEntity? parcel)
    {
        if (parcel is null || parcel.Kind != SpatialEntityKind.Parcel)
        {
            return null;
        }

        var parts = parcel.NaturalKey.Split('/');
        if (parts.Length != 2)
        {
            return new { naturalKey = parcel.NaturalKey };
        }

        return new
        {
            gush = parts[0],
            gushSuffix = "0",
            parcel = parts[1],
            naturalKey = parcel.NaturalKey,
            origin = FactOrigin.OfficialRecord.ToString()
        };
    }

    public static bool HasPlanningCollection(ReportBuildInput input) =>
        input.CollectionRuns.Any(r => r.Kind == CollectionKind.Planning);

    public static bool HasPhase3Collection(ReportBuildInput input) =>
        input.CollectionRuns.Any(r => r.Kind is CollectionKind.UrbanRenewal or CollectionKind.Permits);

    private static object BuildPlanningSection(ReportBuildInput input)
    {
        var planningRun = input.CollectionRuns.FirstOrDefault(r => r.Kind == CollectionKind.Planning);
        var entities = input.Entities.ToDictionary(e => e.Id);
        var planRows = new List<(PlanIdentityPayload Payload, string? Station, Guid EvidenceId, Guid[] FactIds, string[] FindingCodes, object Relevance)>();
        foreach (var relation in input.Relevance.Where(r =>
                     r.RelationType == SpatialRelationType.Intersects && r.SupersededById is null))
        {
            if (!entities.TryGetValue(relation.FromEntityId, out var parcelEntity)
                || !entities.TryGetValue(relation.ToEntityId, out var planEntity)
                || parcelEntity.Kind != SpatialEntityKind.Parcel
                || planEntity.Kind != SpatialEntityKind.Plan)
            {
                continue;
            }

            var identity = input.Facts.FirstOrDefault(f => f.Type == FactType.PlanIdentity && f.SpatialEntityId == planEntity.Id);
            if (identity is null)
            {
                continue;
            }

            var payload = identity.Payload<PlanIdentityPayload>();
            var status = input.Facts.FirstOrDefault(f => f.Type == FactType.PlanStatus && f.SpatialEntityId == planEntity.Id);
            var station = status?.Payload<PlanStatusPayload>().StationDesc;
            var findingCodes = input.Findings
                .Where(fn => fn.FactIds.Contains(identity.Id) || fn.EvidenceIds.Contains(relation.EvidenceId))
                .Where(fn => fn.Code is FindingCode.IntersectingPlanFound or FindingCode.ActivePlanningProcedureFound)
                .Select(fn => fn.Code.ToString())
                .Distinct()
                .ToArray();

            var analysisContext = new AnalysisContext(
                input.PropertyCaseId,
                input.Seller,
                input.Facts,
                input.GeneratedAt,
                input.Relevance,
                input.Entities);
            var relevance = PlanningRelevance.BuildChain(analysisContext, parcelEntity, planEntity);
            planRows.Add((payload, station, identity.EvidenceIds.FirstOrDefault(), new[] { identity.Id }.Concat(status is null ? [] : new[] { status.Id }).ToArray(), findingCodes, relevance));
        }

        var plans = planRows.Select(row => new
        {
            mpId = row.Payload.MpId,
            planNumber = row.Payload.PlanNumber,
            planName = row.Payload.PlanName,
            stationDesc = row.Station,
            mavatLocator = row.Payload.MavatLocator,
            evidenceId = row.EvidenceId,
            factIds = row.FactIds,
            spatialRelationship = "intersects",
            statutoryApplicability = "notInferredFromGeometry",
            groupId = PlanningCustomerPresentation.GroupId(row.Payload.PlanNumber, row.Payload.PlanName, row.Station),
            relevance = row.Relevance,
            findingCodes = row.FindingCodes
        }).ToArray();

        var groups = plans
            .GroupBy(p => p.groupId)
            .Select(g => new
            {
                id = g.Key,
                title = CustomerReportCopy.PlanningGroupTitle(g.Key),
                count = g.Count(),
                plans = g.Select(p => new { p.planNumber, p.planName, p.stationDesc }).ToArray()
            })
            .OrderBy(g => g.id switch { "local" => 0, "national" => 1, "renewal-named" => 2, _ => 3 })
            .ToArray();

        var visibleCount = plans.Count(p => PlanningCustomerPresentation.IncludeInCustomerReport(p.groupId));
        var discovery = input.ReportType == ReportType.Discovery;
        return new
        {
            id = "planning",
            customerSummary = new
            {
                intersectingPlanCount = plans.Length,
                wording = CustomerReportCopy.IntersectingPlansSummary(discovery ? visibleCount : plans.Length),
                spatialDisclaimer = discovery ? CustomerReportCopy.SpatialDisclaimerDiscovery : CustomerReportCopy.SpatialDisclaimer,
                coverageWording = "כיסוי שכבת התכנון המקוונת הוא מתכניות שהוגשו באינטרנט בערך משנת 2011. תכניות ישנות יותר עשויות להתקיים ואינן מופיעות כאן."
            },
            groups,
            coverageNote = new
            {
                code = "XplanOnlinePlansFromAbout2011",
                text = "Planning GIS coverage is limited to plans submitted online from about 2011. Older plans may exist and are not listed here."
            },
            applicabilityNote = new
            {
                code = "SpatialIntersectionIsNotStatutoryApplicability",
                text = "A recorded Intersects relationship means the planning record spatially overlaps the parcel. Statutory applicability is not inferred from geometry; additional official evidence would be required to establish it."
            },
            sourceCoverage = Coverage(CollectionRun.StateFor(input.CollectionRuns, CollectionKind.Planning), planningRun),
            relevanceModel = "SpatialEntityRelations",
            plans,
            noneFoundWording = PlanningNoneFoundWording(planningRun),
            failedWording = PlanningFailedWording(planningRun)
        };
    }

    private static object BuildUrbanRenewalAndPermitsSection(ReportBuildInput input)
    {
        var urbanState = CollectionRun.StateFor(input.CollectionRuns, CollectionKind.UrbanRenewal);
        var permitState = CollectionRun.StateFor(input.CollectionRuns, CollectionKind.Permits);
        var urbanRun = input.CollectionRuns.FirstOrDefault(r => r.Kind == CollectionKind.UrbanRenewal);
        var permitRun = input.CollectionRuns.FirstOrDefault(r => r.Kind == CollectionKind.Permits);
        var entities = input.Entities.ToDictionary(e => e.Id);
        var complexes = new List<object>();
        foreach (var relation in input.Relevance.Where(r =>
                     r.RelationType == SpatialRelationType.Intersects && r.SupersededById is null))
        {
            if (!entities.TryGetValue(relation.FromEntityId, out var parcelEntity)
                || !entities.TryGetValue(relation.ToEntityId, out var project)
                || parcelEntity.Kind != SpatialEntityKind.Parcel
                || project.Kind != SpatialEntityKind.UrbanRenewalProject)
            {
                continue;
            }

            var identity = input.Facts.FirstOrDefault(f =>
                f.Type == FactType.UrbanRenewalComplexIdentity && f.SpatialEntityId == project.Id);
            if (identity is null)
            {
                continue;
            }

            var payload = identity.Payload<UrbanRenewalComplexIdentityPayload>();
            var status = input.Facts.FirstOrDefault(f =>
                f.Type == FactType.UrbanRenewalComplexStatus && f.SpatialEntityId == project.Id);
            var analysisContext = new AnalysisContext(
                input.PropertyCaseId,
                input.Seller,
                input.Facts,
                input.GeneratedAt,
                input.Relevance,
                input.Entities);
            complexes.Add(new
            {
                mithamId = payload.MithamId,
                name = payload.Name,
                spatialRelationship = "intersects",
                statutoryApplicability = "notInferredFromGeometry",
                participation = "notInferredFromGeometry",
                statusText = status?.Payload<UrbanRenewalComplexStatusPayload>().StatusText,
                relevance = Phase3Relevance.BuildComplexChain(analysisContext, parcelEntity, project),
                findingCodes = input.Findings
                    .Where(fn => fn.FactIds.Contains(identity.Id) || fn.EvidenceIds.Contains(relation.EvidenceId))
                    .Where(fn => fn.Code == FindingCode.OfficiallyDeclaredUrbanRenewalComplexSpatiallyOverlapsParcel)
                    .Select(fn => fn.Code.ToString())
                    .Distinct()
                    .ToArray(),
                evidenceId = identity.EvidenceIds.FirstOrDefault(),
                factIds = new[] { identity.Id }.Concat(status is null ? [] : new[] { status.Id }).ToArray()
            });
        }

        var issuedFacts = input.Facts.Where(f => f.Type == FactType.BuildingPermitIdentity).ToArray();
        var issuedEvidence = issuedFacts.SelectMany(f => f.EvidenceIds).ToHashSet();
        var applications = input.Facts.Where(f => f.Type == FactType.PermitApplicationIdentity && !f.EvidenceIds.Any(issuedEvidence.Contains)).Select(f =>
        {
            var p = f.Payload<PermitApplicationIdentityPayload>();
            var status = input.Facts.FirstOrDefault(s =>
                s.Type == FactType.PermitApplicationStatus && s.EvidenceIds.Intersect(f.EvidenceIds).Any());
            return new
            {
                kind = "PermitApplication",
                requestNum = p.RequestNum,
                addressesText = p.AddressesText,
                requestStage = status?.Payload<PermitApplicationStatusPayload>().RequestStage,
                tama38Flag = p.Tama38Flag,
                spatialRelationship = "intersects",
                appliesToSubParcel = "notInferredFromGeometry",
                evidenceId = f.EvidenceIds.FirstOrDefault(),
                factId = f.Id,
                findingCodes = input.Findings
                    .Where(fn => fn.FactIds.Contains(f.Id) && fn.Code is FindingCode.PermitApplicationSpatiallyOverlapsParcel or FindingCode.Tama38FlagOnMunicipalPermit)
                    .Select(fn => fn.Code.ToString())
                    .ToArray()
            };
        }).ToArray();

        var issued = issuedFacts.Select(f =>
        {
            var p = f.Payload<BuildingPermitIdentityPayload>();
            return new
            {
                kind = "IssuedBuildingPermit",
                requestNum = p.RequestNum,
                permissionNum = p.PermissionNum,
                issuedAt = p.IssuedAt,
                addressesText = p.AddressesText,
                spatialRelationship = "intersects",
                appliesToSubParcel = "notInferredFromGeometry",
                evidenceId = f.EvidenceIds.FirstOrDefault(),
                factId = f.Id,
                findingCodes = input.Findings
                    .Where(fn => fn.FactIds.Contains(f.Id) && fn.Code == FindingCode.IssuedBuildingPermitSpatiallyOverlapsParcel)
                    .Select(fn => fn.Code.ToString())
                    .ToArray()
            };
        }).ToArray();

        string? noneFoundWording = PermitNoneFoundWording(permitState, permitRun);
        string? failedWording = permitState == CollectionState.Failed && permitRun is not null
            ? $"The Tel Aviv permit GIS query failed as of {permitRun.RetrievedAt:O}. Absence of a permit is not determined."
            : null;

        return new
        {
            id = "urbanRenewalAndPermits",
            applicabilityNote = new
            {
                code = "SpatialIntersectionIsNotParticipationOrStatutoryApplicability",
                text = "A recorded Intersects relationship means geometries overlap. It does not mean the unit participates in a project, that a plan legally applies, or that a permit authorizes works in this apartment."
            },
            coverageNote = new
            {
                declaredComplexes = "MOCH declared Pinui-Binui complexes in the successfully queried open dataset as of retrievedAt. Building-scale TAMA-38 is not this table.",
                permits = "Tel Aviv IView2 layer 772 polygons intersecting the parcel. Municipal GIS is for notice only. Other cities were not queried.",
                plans = "XPLAN online plans from about 2011 (Phase 2 coverage)."
            },
            sourceCoverage = new
            {
                declaredComplexes = Coverage(urbanState, urbanRun),
                permits = Coverage(permitState, permitRun)
            },
            declaredComplexes = complexes,
            planning = new { @ref = "planning section schema 1.1 or omitted when planning was not collected" },
            permits = new
            {
                collectionState = permitState.ToString(),
                applications,
                issued,
                noneFoundWording,
                failedWording
            },
            observedEvents = input.ObservedEvents.Select(e => new
            {
                spatialEntityId = e.SpatialEntityId,
                evidenceId = e.EvidenceId,
                observedAt = e.ObservedAt,
                milestone = e.Milestone.ToString(),
                label = e.Label
            }).ToArray(),
            claimsChecked = input.Assessments.Select(a =>
            {
                var claim = input.Claims.FirstOrDefault(c => c.Id == a.ClaimId);
                return new
                {
                    claimId = a.ClaimId,
                    claimType = claim?.ClaimType.ToString(),
                    statement = claim?.Statement,
                    status = a.Status.ToString(),
                    ruleId = a.RuleId,
                    why = a.Explanation.Parameters.TryGetProperty("note", out var note) ? note.GetString() : a.Explanation.Code,
                    explanation = a.Explanation,
                    factIds = a.FactIds,
                    evidenceIds = a.EvidenceIds
                };
            }).ToArray(),
            reviewItems = input.Findings
                .Where(f => f.Severity == FindingSeverity.ReviewRequired
                    && f.Code is FindingCode.SellerPinuiBinuiClaimPartiallySupported
                        or FindingCode.SellerPinuiBinuiClaimNotSupportedByCollectedEvidence
                        or FindingCode.SellerPermitTimingClaimUnableToVerify
                        or FindingCode.SellerSigningClaimUnableToVerify)
                .Select(ToReviewItem)
                .ToArray()
        };
    }

    private static object Coverage(CollectionState state, CollectionRun? run) => new
    {
        state = state.ToString(),
        collectedAt = run?.RetrievedAt,
        retrievedAt = run?.RetrievedAt,
        sourceName = run?.SourceName,
        matchCount = run?.MatchCount,
        note = run?.Note,
        errorCode = run?.ErrorCode,
        acquisition = AcquisitionLabel(run?.Acquisition),
        collectorVersion = run?.CollectorVersion,
        parserVersion = run?.ParserVersion,
        observationId = run?.SharedCollectionObservationId
    };

    private static string? AcquisitionLabel(CollectionAcquisition? acquisition) =>
        acquisition switch
        {
            CollectionAcquisition.ReusedSharedObservation => "reusedPriorSuccessfulCollection",
            CollectionAcquisition.ExternalQuery => "queriedForThisInvestigation",
            _ => null
        };

    private static string? PermitNoneFoundWording(CollectionState state, CollectionRun? run)
    {
        if (state != CollectionState.CollectedNoMatch || run is null)
        {
            return null;
        }

        if (run.Acquisition == CollectionAcquisition.ReusedSharedObservation)
        {
            return $"No matching permit was found in Tel Aviv IView2 layer 772 in a successful collection performed on {run.RetrievedAt:O}. This investigation reused that result; the source was not queried again. This is not a determination that no permit exists.";
        }

        return $"No permit application or issued permit was found in Tel Aviv IView2 layer 772 intersecting this parcel as of {run.RetrievedAt:O}. This is not a determination that no permit exists.";
    }

    private static string? PlanningNoneFoundWording(CollectionRun? run)
    {
        if (run is null || run.State != CollectionState.CollectedNoMatch)
        {
            return null;
        }

        if (run.Acquisition == CollectionAcquisition.ReusedSharedObservation)
        {
            return $"No matching plan was found in Planning Administration XPLAN layer 1 in a successful collection performed on {run.RetrievedAt:O}. This investigation reused that result; the source was not queried again.";
        }

        return $"No matching plan was found in Planning Administration XPLAN layer 1 intersecting this parcel as of {run.RetrievedAt:O}.";
    }

    private static string? PlanningFailedWording(CollectionRun? run) =>
        run is { State: CollectionState.Failed }
            ? $"The Planning Administration XPLAN query failed as of {run.RetrievedAt:O}. Absence of a plan is not determined."
            : null;

    private static ReportReviewItem ToReviewItem(Finding finding) =>
        new(
            finding.Code.ToString(),
            finding.Severity.ToString(),
            finding.RuleId,
            finding.RuleVersion,
            finding.Explanation,
            finding.FactIds.ToArray(),
            finding.EvidenceIds.ToArray());

    private static object ToCustomerReviewItem(Finding finding)
    {
        var copy = finding.Code == FindingCode.ActivePlanningProcedureFound
            ? CustomerReportCopy.ActivePlanningCustomer(
                StringParam(finding.Explanation, "planNumber"),
                StringParam(finding.Explanation, "stationDesc"))
            : CustomerReportCopy.Finding(finding.Code);
        return new
        {
            code = finding.Code.ToString(),
            severity = finding.Severity.ToString(),
            ruleId = finding.RuleId,
            ruleVersion = finding.RuleVersion,
            customerLabel = copy.Label,
            customerExplanation = copy.Explanation,
            explanation = finding.Explanation,
            factIds = finding.FactIds.ToArray(),
            evidenceIds = finding.EvidenceIds.ToArray()
        };
    }

    private static string StringParam(FindingExplanation explanation, string name) =>
        explanation.Parameters.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static object CoverageJson(ReportCoverageItem item) => new
    {
        id = item.Id,
        label = item.Label,
        state = item.State.ToString(),
        qualifier = item.Qualifier,
        customerWording = item.CustomerWording
    };

    private static object SellerComparison(ReportBuildInput input, Finding? ownershipFinding)
    {
        if (!SellerIdentity.IsProvided(input.Seller?.DisplayName))
        {
            return new
            {
                state = "NotProvided",
                customerLabel = "לא נמסר שם מוכר",
                customerExplanation = CustomerReportCopy.SellerNotProvided
            };
        }

        if (!SellerIdentity.IsEvaluable(input.Seller?.DisplayName))
        {
            return new
            {
                state = "NotEvaluated",
                customerLabel = "השוואת מוכר לא בוצעה",
                customerExplanation = CustomerReportCopy.SellerNotEvaluated
            };
        }

        if (ownershipFinding?.Code == FindingCode.SellerMatchesRegisteredOwner)
        {
            var copy = CustomerReportCopy.Finding(FindingCode.SellerMatchesRegisteredOwner);
            return new { state = "Match", customerLabel = copy.Label, customerExplanation = copy.Explanation };
        }

        if (ownershipFinding?.Code == FindingCode.SellerDoesNotMatchRegisteredOwner)
        {
            var copy = CustomerReportCopy.Finding(FindingCode.SellerDoesNotMatchRegisteredOwner);
            return new { state = "Mismatch", customerLabel = copy.Label, customerExplanation = copy.Explanation };
        }

        return new
        {
            state = "NotEvaluated",
            customerLabel = "השוואת מוכר לא בוצעה",
            customerExplanation = CustomerReportCopy.SellerNotEvaluated
        };
    }

    private static string[] SummaryBullets(
        bool identityVerified,
        bool landRegistryReviewed,
        bool planningCollected,
        int reviewCount,
        bool incompleteCoverage)
    {
        var bullets = new List<string>();
        bullets.Add(identityVerified
            ? "זהות החלקה אומתה מול מקור קדסטרי רשמי."
            : "זהות החלקה לא אומתה בדוח זה.");
        bullets.Add(landRegistryReviewed
            ? "נסח רישום מקרקעין רשמי נבדק במסגרת התיק."
            : "נסח רישום מקרקעין לא נבדק בדוח זה.");
        bullets.Add(planningCollected
            ? "מידע תכנוני נאסף ממנהל התכנון (XPLAN)."
            : "מידע תכנוני טרם נאסף.");
        bullets.Add(CustomerReportCopy.FindingsSummary(reviewCount, incompleteCoverage));
        return bullets.ToArray();
    }

    private static object[] MethodologyItems(IReadOnlyList<EvidenceRecord> evidence, bool discovery = false)
    {
        var items = new List<object>();
        if (evidence.Any(e => e.Source.Kind == SourceKind.SurveyOfIsrael))
        {
            items.Add(new
            {
                name = "המרכז למיפוי ישראל",
                role = discovery
                    ? "אימות זהות החלקה וגבולותיה"
                    : "אימות זהות החלקה וגיאומטריה קדסטרלית"
            });
        }

        if (evidence.Any(e => e.Source.Kind == SourceKind.LandRegistry))
        {
            items.Add(new { name = "נסח רישום מקרקעין", role = "זהות היחידה הרשומה, בעלות, וסעיפי נסח שפוענחו" });
        }

        if (evidence.Any(e => e.Source.Kind == SourceKind.PlanningAdministration))
        {
            items.Add(new { name = "מנהל התכנון / XPLAN", role = "רשומות תכנון שמתחמן הגיאוגרפי חופף לחלקה" });
        }

        if (items.Count == 0)
        {
            items.Add(new { name = "מקורות התיק", role = "הראיות שנאספו בתיק זה" });
        }

        return items.ToArray();
    }
}

public sealed record ReportBuildInput(
    Guid ReportId,
    Guid PropertyCaseId,
    DateTimeOffset GeneratedAt,
    PropertyAddress Address,
    CaseParty? Seller,
    IReadOnlyList<Fact> Facts,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<EvidenceRecord> Evidence,
    IReadOnlyList<SpatialEntityRelation>? Relations = null,
    IReadOnlyList<SpatialEntity>? SpatialEntities = null,
    IReadOnlyList<Claim>? CaseClaims = null,
    IReadOnlyList<ClaimAssessment>? ClaimAssessments = null,
    IReadOnlyList<CollectionRun>? Runs = null,
    IReadOnlyList<ObservedEvent>? Events = null,
    IReadOnlyDictionary<string, string>? LandRegistrySectionCoverage = null)
{
    public ReportType ReportType { get; init; } = ReportType.SpecificUnitDueDiligence;
    public SpatialEntity? ResolvedParcel { get; init; }
    public IReadOnlyList<SpatialEntityRelation> Relevance => Relations ?? [];
    public IReadOnlyList<SpatialEntity> Entities => SpatialEntities ?? [];
    public IReadOnlyList<Claim> Claims => CaseClaims ?? [];
    public IReadOnlyList<ClaimAssessment> Assessments => ClaimAssessments ?? [];
    public IReadOnlyList<CollectionRun> CollectionRuns => Runs ?? [];
    public IReadOnlyList<ObservedEvent> ObservedEvents => Events ?? [];
}

public sealed class ReportSnapshot
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public required string SchemaVersion { get; init; }
    public required string RuleSetVersion { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ReportType ReportType { get; init; }
    public required ReportDisclaimer Disclaimer { get; init; }
    public required IReadOnlyList<object> Sections { get; init; }
}

public sealed record ReportDisclaimer(string Code, string Text, string? CustomerText = null);

public sealed record ReportFindingRef(string Code, string Severity);

public sealed record ReportReviewItem(
    string Code,
    string Severity,
    string RuleId,
    string RuleVersion,
    FindingExplanation Explanation,
    IReadOnlyList<Guid> FactIds,
    IReadOnlyList<Guid> EvidenceIds);
