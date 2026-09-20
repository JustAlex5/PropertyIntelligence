using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Infrastructure.Collectors.Address;

public sealed class UnavailableAddressResolver : IAddressResolver
{
    public Task<AddressResolution> ResolveAsync(PropertyAddress address, CancellationToken cancellationToken)
    {
        _ = address;
        _ = cancellationToken;
        return Task.FromResult(new AddressResolution(AddressResolutionStatus.Unavailable, []));
    }
}
