namespace PropertyIntelligence.Application.Collections;

public static class CadastreSourceGuard
{
    public const string Fixture = "Fixture";
    public const string LiveSoiWfs = "LiveSoiWfs";
    public const string Unavailable = "Unavailable";

    public static bool IsProduction(string? environmentName) =>
        string.Equals(environmentName, "Production", StringComparison.OrdinalIgnoreCase);

    public static bool LiveGisEnabled(CollectorRuntimeOptions options) =>
        options.PersistLiveGovernmentPayloads
        || options.PlanningSource.Equals("LiveXplan", StringComparison.OrdinalIgnoreCase)
        || options.PermitSource.Equals("LiveTelAvivIView2", StringComparison.OrdinalIgnoreCase);

    public static bool FixtureCadastreForbidden(CollectorRuntimeOptions options, string? environmentName) =>
        IsProduction(environmentName) || LiveGisEnabled(options);

    public static void EnsureSafe(CollectorRuntimeOptions options, string? environmentName)
    {
        var cadastre = Normalize(options.CadastreSource);
        var address = Normalize(options.AddressResolutionSource);
        var forbidden = FixtureCadastreForbidden(options, environmentName);
        if (cadastre.Equals(Fixture, StringComparison.OrdinalIgnoreCase) && forbidden)
        {
            throw new InvalidOperationException(
                "Fixture cadastral providers cannot be used in Production or with live GIS collection. Set Collectors:CadastreSource to LiveSoiWfs or Unavailable.");
        }

        if (address.Equals(Fixture, StringComparison.OrdinalIgnoreCase) && forbidden)
        {
            throw new InvalidOperationException(
                "Fixture address resolvers cannot be used in Production or with live GIS collection. Set Collectors:AddressResolutionSource to Unavailable.");
        }
    }

    public static string ResolveCadastreImplementation(CollectorRuntimeOptions options, string? environmentName)
    {
        EnsureSafe(options, environmentName);
        var cadastre = Normalize(options.CadastreSource);
        if (cadastre.Equals(Fixture, StringComparison.OrdinalIgnoreCase))
        {
            return Fixture;
        }

        if (cadastre.Equals(LiveSoiWfs, StringComparison.OrdinalIgnoreCase)
            && options.PersistLiveGovernmentPayloads)
        {
            return LiveSoiWfs;
        }

        return Unavailable;
    }

    public static string ResolveAddressImplementation(CollectorRuntimeOptions options, string? environmentName)
    {
        EnsureSafe(options, environmentName);
        var address = Normalize(options.AddressResolutionSource);
        if (address.Equals(Fixture, StringComparison.OrdinalIgnoreCase))
        {
            return Fixture;
        }

        return Unavailable;
    }

    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? Unavailable : value.Trim();
}
