using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Collections;
using PropertyIntelligence.Infrastructure.Collectors.Address;
using PropertyIntelligence.Infrastructure.Collectors.Cadastre;
using PropertyIntelligence.Infrastructure.Collections;
using PropertyIntelligence.Infrastructure.Collectors.Permits;
using PropertyIntelligence.Infrastructure.Collectors.Planning;
using PropertyIntelligence.Infrastructure.Collectors.UrbanRenewal;
using PropertyIntelligence.Infrastructure.Fixtures;
using PropertyIntelligence.Infrastructure.Parsing;
using PropertyIntelligence.Infrastructure.Persistence;
using PropertyIntelligence.Infrastructure.Rendering;
using PropertyIntelligence.Infrastructure.Spatial;
using PropertyIntelligence.Infrastructure.Storage;

namespace PropertyIntelligence.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? environmentName = null)
    {
        var connectionString = configuration.GetConnectionString("PropertyIntelligence")
            ?? "Host=localhost;Port=5432;Database=propertyintelligence;Username=pi;Password=pi";

        var collectorOptions = new CollectorRuntimeOptions
        {
            PlanningSource = configuration["Collectors:PlanningSource"] ?? "Fixture",
            UrbanRenewalSource = configuration["Collectors:UrbanRenewalSource"] ?? "Fixture",
            PermitSource = configuration["Collectors:PermitSource"] ?? "Fixture",
            CadastreSource = configuration["Collectors:CadastreSource"] ?? CadastreSourceGuard.Unavailable,
            AddressResolutionSource = configuration["Collectors:AddressResolutionSource"] ?? CadastreSourceGuard.Unavailable,
            PersistLiveGovernmentPayloads = bool.TryParse(configuration["Collectors:PersistLiveGovernmentPayloads"], out var persist) && persist,
            XplanQueryUrl = configuration["Collectors:XplanQueryUrl"]
                ?? "https://ags.iplan.gov.il/arcgisiplan/rest/services/PlanningPublic/Xplan/MapServer/1/query",
            TelAvivIView2QueryUrl = configuration["Collectors:TelAvivIView2QueryUrl"]
                ?? "https://gisn.tel-aviv.gov.il/arcgis/rest/services/IView2/MapServer/772/query",
            SoiWfsUrl = configuration["Collectors:SoiWfsUrl"]
                ?? "https://open.govmap.gov.il/geoserver/opendata/wfs",
            SoiWfsTypeName = configuration["Collectors:SoiWfsTypeName"] ?? "opendata:Parcels_ITM",
            SoiWfsMaxFeatures = int.TryParse(configuration["Collectors:SoiWfsMaxFeatures"], out var soiMax) ? soiMax : 5,
            MaxPages = int.TryParse(configuration["Collectors:MaxPages"], out var pages) ? pages : 5
        };
        var cadastreImplementation = CadastreSourceGuard.ResolveCadastreImplementation(collectorOptions, environmentName);
        var addressImplementation = CadastreSourceGuard.ResolveAddressImplementation(collectorOptions, environmentName);
        services.AddSingleton(collectorOptions);

        var freshnessOptions = BindFreshnessOptions(configuration);
        services.AddSingleton(freshnessOptions);

        services.Configure<ObjectStorageOptions>(configuration.GetSection(ObjectStorageOptions.SectionName));
        if (string.IsNullOrWhiteSpace(configuration[$"{ObjectStorageOptions.SectionName}:LocalRoot"]))
        {
            services.PostConfigure<ObjectStorageOptions>(options =>
            {
                if (string.IsNullOrWhiteSpace(options.LocalRoot))
                {
                    options.LocalRoot = Path.Combine(Path.GetTempPath(), "property-intelligence-object-storage");
                }
            });
        }

        services.AddDbContext<PropertyIntelligenceDbContext>(options =>
            options.UseNpgsql(connectionString, o => o.UseNetTopologySuite()));
        services.AddScoped<IPropertyCaseRepository, PropertyCaseRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<ICaseAccessRepository, CaseAccessRepository>();
        services.AddScoped<ISecurityAudit, SecurityAuditWriter>();
        services.AddScoped<IBrandingRepository, BrandingRepository>();
        services.AddScoped<IReportPdfRepository, ReportPdfRepository>();
        services.AddSingleton<IObjectStorage, LocalFileObjectStorage>();
        services.AddScoped<IAssetStore, AssetStore>();
        services.AddSingleton<IReportPdfRenderer, QuestPdfReportRenderer>();
        services.AddScoped<SpatialKnowledgeRepository>();
        services.AddScoped<ISpatialKnowledgeRepository>(sp => sp.GetRequiredService<SpatialKnowledgeRepository>());
        services.AddScoped<ISharedKnowledgeWriter>(sp => sp.GetRequiredService<SpatialKnowledgeRepository>());
        services.AddScoped<ISharedCollectionObservationStore>(sp => sp.GetRequiredService<SpatialKnowledgeRepository>());
        services.AddScoped<ICollectionSingleFlight, PostgresCollectionSingleFlight>();
        services.TryAddSingleton<IClock, SystemClock>();
        services.AddSingleton<IFixtureCatalog, EmbeddedFixtureCatalog>();
        services.AddSingleton<ILandRegistryParser, MockTabuParser>();
        services.AddSingleton<IPdfDocumentExtractor, PdfPigDocumentExtractor>();
        services.AddSingleton<IOfficialTabuPdfParser, OfficialTabuPdfParser>();
        services.AddSingleton<ISpatialPredicate, NetTopologySpatialPredicate>();
        RegisterAddressResolver(services, addressImplementation);
        RegisterCadastralParcelProvider(services, cadastreImplementation);

        if (collectorOptions.PlanningSource.Equals("LiveXplan", StringComparison.OrdinalIgnoreCase)
            && collectorOptions.PersistLiveGovernmentPayloads)
        {
            services.AddHttpClient<IPlanningFeatureCollector, LiveXplanPlanningCollector>();
        }
        else
        {
            services.AddSingleton<IPlanningFeatureCollector, FixturePlanningFeatureCollector>();
        }

        if (collectorOptions.UrbanRenewalSource.Equals("Empty", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IUrbanRenewalComplexProvider, EmptyUrbanRenewalComplexProvider>();
        }
        else
        {
            services.AddSingleton<IUrbanRenewalComplexProvider, FixtureUrbanRenewalComplexProvider>();
        }

        if (collectorOptions.PermitSource.Equals("Empty", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IMunicipalPermitCollector, EmptyMunicipalPermitCollector>();
        }
        else if (collectorOptions.PermitSource.Equals("Failing", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IMunicipalPermitCollector, FailingMunicipalPermitCollector>();
        }
        else if (collectorOptions.PermitSource.Equals("LiveTelAvivIView2", StringComparison.OrdinalIgnoreCase)
            && collectorOptions.PersistLiveGovernmentPayloads)
        {
            services.AddHttpClient<IMunicipalPermitCollector, LiveTelAvivPermitCollector>();
        }
        else
        {
            services.AddSingleton<IMunicipalPermitCollector, FixtureMunicipalPermitCollector>();
        }

        return services;
    }

    private static void RegisterAddressResolver(IServiceCollection services, string implementation)
    {
        if (implementation.Equals(CadastreSourceGuard.Fixture, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IAddressResolver, FixtureAddressResolver>();
            return;
        }

        services.AddSingleton<IAddressResolver, UnavailableAddressResolver>();
    }

    private static void RegisterCadastralParcelProvider(IServiceCollection services, string implementation)
    {
        if (implementation.Equals(CadastreSourceGuard.Fixture, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<FixtureParcelGeometryProvider>();
            services.AddSingleton<IParcelGeometryProvider>(sp => sp.GetRequiredService<FixtureParcelGeometryProvider>());
            services.AddSingleton<ICadastralParcelProvider, FixtureCadastralParcelProvider>();
            return;
        }

        if (implementation.Equals(CadastreSourceGuard.LiveSoiWfs, StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<ICadastralParcelProvider, LiveSoiWfsCadastralParcelProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "PropertyIntelligence/cadastral-validation");
            });
            return;
        }

        services.AddSingleton<ICadastralParcelProvider, UnavailableCadastralParcelProvider>();
    }

    private static KnowledgeFreshnessOptions BindFreshnessOptions(IConfiguration configuration)
    {
        var options = new KnowledgeFreshnessOptions
        {
            PolicyId = configuration["KnowledgeFreshness:PolicyId"] ?? "SourceAgeAndVersionPolicy",
            PolicyVersion = configuration["KnowledgeFreshness:PolicyVersion"] ?? "1.0",
            SingleFlightLockTimeoutSeconds = configuration.GetValue("KnowledgeFreshness:SingleFlightLockTimeoutSeconds", 30),
            LeaderWorkTimeoutSeconds = configuration.GetValue("KnowledgeFreshness:LeaderWorkTimeoutSeconds", 60)
        };
        foreach (var source in new[] { "XplanLayer1", "MochDeclaredComplexes", "TelAvivIView2Layer772" })
        {
            var section = configuration.GetSection($"KnowledgeFreshness:Sources:{source}");
            options.Sources[source] = new SourceFreshnessOptions
            {
                MaxAgeHours = section.GetValue<double?>("MaxAgeHours"),
                CollectorId = section["CollectorId"],
                CollectorVersion = section["CollectorVersion"],
                ParserId = section["ParserId"],
                ParserVersion = section["ParserVersion"]
            };
        }

        return options;
    }
}
