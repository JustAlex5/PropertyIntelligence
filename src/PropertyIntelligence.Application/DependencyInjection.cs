using Microsoft.Extensions.DependencyInjection;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Access;
using PropertyIntelligence.Application.Analysis;
using PropertyIntelligence.Application.Authorization;
using PropertyIntelligence.Application.Claims;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Application.Identity;
using PropertyIntelligence.Application.Branding;
using PropertyIntelligence.Application.PropertyCases;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Application.Resolution;

namespace PropertyIntelligence.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICurrentActorAccessor, CurrentActor>();
        services.AddScoped<ICurrentActor>(sp => sp.GetRequiredService<ICurrentActorAccessor>());
        services.AddScoped<ICaseAccessEvaluator, CaseAccessEvaluator>();
        services.AddScoped<GetCurrentAccount>();
        services.AddScoped<UpdateCurrentAccount>();
        services.AddScoped<CreateOrganization>();
        services.AddScoped<ListMyOrganizations>();
        services.AddScoped<ListOrganizationMembers>();
        services.AddScoped<InviteOrganizationMember>();
        services.AddScoped<AcceptOrganizationInvitation>();
        services.AddScoped<RevokeOrganizationInvitation>();
        services.AddScoped<RemoveOrganizationMember>();
        services.AddScoped<ListCaseAccess>();
        services.AddScoped<GrantCaseAccess>();
        services.AddScoped<RevokeCaseAccess>();
        services.AddScoped<CreatePropertyCase>();
        services.AddScoped<ListPropertyCases>();
        services.AddScoped<GetPropertyCase>();
        services.AddScoped<IngestFixtureEvidence>();
        services.AddScoped<IngestOfficialLandRegistryExtract>();
        services.AddScoped<GetLandRegistryExtract>();
        services.AddScoped<GetLandRegistryExtractContent>();
        services.AddScoped<ResolvePropertyCase>();
        services.AddScoped<ValidateAndBindCadastralParcel>();
        services.AddScoped<CollectPlanningKnowledge>();
        services.AddScoped<CollectUrbanRenewalKnowledge>();
        services.AddScoped<CollectPermitKnowledge>();
        services.AddScoped<SourceAgeAndVersionFreshnessPolicy>();
        services.AddScoped<IPropertyKnowledgeFreshnessPolicy>(sp => sp.GetRequiredService<SourceAgeAndVersionFreshnessPolicy>());
        services.AddScoped<PropertyKnowledgeCollectionGateway>();
        services.AddScoped<ICurrentEligibleSharedKnowledge, CurrentEligibleSharedKnowledge>();
        services.AddScoped<CreateClaim>();
        services.AddScoped<GetClaims>();
        services.AddScoped<AnalyzePropertyCase>();
        services.AddScoped<GetFindings>();
        services.AddScoped<GenerateReport>();
        services.AddScoped<GetReport>();
        services.AddScoped<GetOrganizationBranding>();
        services.AddScoped<UpdateOrganizationBranding>();
        services.AddScoped<UploadOrganizationLogo>();
        services.AddScoped<GetOrganizationLogo>();
        services.AddScoped<GenerateReportPdf>();
        services.AddScoped<GetReportPdf>();
        return services;
    }
}
