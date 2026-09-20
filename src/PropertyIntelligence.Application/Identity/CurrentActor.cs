using PropertyIntelligence.Application.Abstractions;

namespace PropertyIntelligence.Application.Identity;

public sealed class CurrentActor : ICurrentActorAccessor
{
    public Guid AccountId { get; private set; }
    public string ExternalIdentityId { get; private set; } = "";
    public bool IsSet { get; private set; }

    public void Set(Guid accountId, string externalIdentityId)
    {
        AccountId = accountId;
        ExternalIdentityId = externalIdentityId;
        IsSet = true;
    }
}
