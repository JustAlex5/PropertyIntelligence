using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Spatial;

namespace PropertyIntelligence.Infrastructure.Collectors.Cadastre;

public sealed class UnavailableCadastralParcelProvider(IClock clock) : ICadastralParcelProvider
{
    public const string ProviderName = "Cadastral source unavailable";

    public Task<CadastralParcelValidationResult> ValidateAndGetParcelAsync(
        CadastralParcelIdentity identity,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        return Task.FromResult(CadastralParcelValidationResult.Failed(
            CadastralValidationStatus.SourceUnavailable,
            identity,
            ProviderName,
            "cadastre:unavailable",
            false,
            clock.UtcNow,
            "No licensed live cadastral source is configured. Fixture cadastre was not used."));
    }
}
