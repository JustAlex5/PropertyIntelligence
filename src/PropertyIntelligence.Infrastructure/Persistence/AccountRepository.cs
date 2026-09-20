using Microsoft.EntityFrameworkCore;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class AccountRepository(PropertyIntelligenceDbContext db) : IAccountRepository
{
    public async Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Account?> GetByExternalIdentityAsync(string provider, string externalIdentityId, CancellationToken cancellationToken)
    {
        var row = await db.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ExternalIdentityProvider == provider && x.ExternalIdentityId == externalIdentityId,
                cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Account> GetOrCreateForExternalIdentityAsync(
        string provider,
        string externalIdentityId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existing = await GetByExternalIdentityAsync(provider, externalIdentityId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = new Account
        {
            Id = Guid.NewGuid(),
            ExternalIdentityProvider = provider,
            ExternalIdentityId = externalIdentityId,
            Status = AccountStatus.Active,
            PreferredUsageType = UsageType.Individual,
            CreatedAt = now,
            UpdatedAt = now
        };

        try
        {
            return await AddAsync(created, cancellationToken);
        }
        catch (ConflictException)
        {
            return await GetByExternalIdentityAsync(provider, externalIdentityId, cancellationToken)
                ?? throw new ConflictException("AccountConflict", "Account could not be provisioned.");
        }
    }

    public async Task<Account> AddAsync(Account account, CancellationToken cancellationToken)
    {
        db.Accounts.Add(new AccountEntity
        {
            Id = account.Id,
            ExternalIdentityProvider = account.ExternalIdentityProvider,
            ExternalIdentityId = account.ExternalIdentityId,
            Status = account.Status.ToString(),
            PreferredUsageType = account.PreferredUsageType.ToString(),
            ProfessionalType = account.ProfessionalType?.ToString(),
            OnboardingCompletedAt = account.OnboardingCompletedAt,
            CreatedAt = account.CreatedAt,
            UpdatedAt = account.UpdatedAt
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueConstraint.IsViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("DuplicateAccount", "An account already exists for this identity.");
        }

        return account;
    }

    public async Task UpdateAsync(Account account, CancellationToken cancellationToken)
    {
        var row = await db.Accounts.FirstAsync(x => x.Id == account.Id, cancellationToken);
        row.Status = account.Status.ToString();
        row.PreferredUsageType = account.PreferredUsageType.ToString();
        row.ProfessionalType = account.ProfessionalType?.ToString();
        row.OnboardingCompletedAt = account.OnboardingCompletedAt;
        row.UpdatedAt = account.UpdatedAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Account ToDomain(AccountEntity row) => new()
    {
        Id = row.Id,
        ExternalIdentityProvider = row.ExternalIdentityProvider,
        ExternalIdentityId = row.ExternalIdentityId,
        Status = Enum.Parse<AccountStatus>(row.Status),
        PreferredUsageType = Enum.Parse<UsageType>(row.PreferredUsageType),
        ProfessionalType = string.IsNullOrWhiteSpace(row.ProfessionalType)
            ? null
            : Enum.Parse<ProfessionalType>(row.ProfessionalType),
        OnboardingCompletedAt = row.OnboardingCompletedAt,
        CreatedAt = row.CreatedAt,
        UpdatedAt = row.UpdatedAt
    };
}
