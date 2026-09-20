using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Infrastructure.Collectors.Address;

public sealed class FixtureAddressResolver : IAddressResolver
{
    public Task<AddressResolution> ResolveAsync(PropertyAddress address, CancellationToken cancellationToken)
    {
        if (address.City == "תל אביב-יפו" && address.Street == "שדרות בן גוריון" && address.HouseNumber == "10")
        {
            return Task.FromResult(new AddressResolution(
                AddressResolutionStatus.Unique,
                [new AddressParcelCandidate("6962", "123", "fixture:govmap-searchAndLocate", "mock-unique")]));
        }

        if (address.City == "תל אביב-יפו" && address.Street == "רחוב רב חלקות" && address.HouseNumber == "1")
        {
            return Task.FromResult(new AddressResolution(
                AddressResolutionStatus.Ambiguous,
                [
                    new AddressParcelCandidate("100", "1", "fixture:govmap-searchAndLocate", "mock-a"),
                    new AddressParcelCandidate("100", "2", "fixture:govmap-searchAndLocate", "mock-b")
                ]));
        }

        return Task.FromResult(new AddressResolution(AddressResolutionStatus.NotFound, []));
    }
}
