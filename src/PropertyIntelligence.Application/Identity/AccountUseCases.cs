using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;

namespace PropertyIntelligence.Application.Identity;

public sealed record AccountProfile(
    Guid Id,
    string ExternalIdentityId,
    AccountStatus Status,
    UsageType PreferredUsageType,
    ProfessionalType? ProfessionalType);

public sealed class GetCurrentAccount(ICurrentActorAccessor actor, IAccountRepository accounts)
{
    public async Task<AccountProfile> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsSet)
        {
            throw new NotFoundException("AccountNotFound", "Account was not found.");
        }

        var account = await accounts.GetByIdAsync(actor.AccountId, cancellationToken)
            ?? throw new NotFoundException("AccountNotFound", "Account was not found.");
        return new AccountProfile(
            account.Id,
            account.ExternalIdentityId,
            account.Status,
            account.PreferredUsageType,
            account.ProfessionalType);
    }
}

public sealed record UpdateAccountProfileCommand(UsageType PreferredUsageType, ProfessionalType? ProfessionalType);

public sealed class UpdateCurrentAccount(ICurrentActorAccessor actor, IAccountRepository accounts, IClock clock)
{
    public async Task<AccountProfile> ExecuteAsync(UpdateAccountProfileCommand command, CancellationToken cancellationToken)
    {
        if (!actor.IsSet)
        {
            throw new NotFoundException("AccountNotFound", "Account was not found.");
        }

        var account = await accounts.GetByIdAsync(actor.AccountId, cancellationToken)
            ?? throw new NotFoundException("AccountNotFound", "Account was not found.");
        var updated = new Account
        {
            Id = account.Id,
            ExternalIdentityProvider = account.ExternalIdentityProvider,
            ExternalIdentityId = account.ExternalIdentityId,
            Status = account.Status,
            PreferredUsageType = command.PreferredUsageType,
            ProfessionalType = command.PreferredUsageType == UsageType.Professional ? command.ProfessionalType : null,
            OnboardingCompletedAt = account.OnboardingCompletedAt ?? clock.UtcNow,
            CreatedAt = account.CreatedAt,
            UpdatedAt = clock.UtcNow
        };
        await accounts.UpdateAsync(updated, cancellationToken);
        return new AccountProfile(
            updated.Id,
            updated.ExternalIdentityId,
            updated.Status,
            updated.PreferredUsageType,
            updated.ProfessionalType);
    }
}
