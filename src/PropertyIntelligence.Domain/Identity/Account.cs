namespace PropertyIntelligence.Domain.Identity;

public sealed class Account
{
    public required Guid Id { get; init; }
    public required string ExternalIdentityProvider { get; init; }
    public required string ExternalIdentityId { get; init; }
    public required AccountStatus Status { get; init; }
    public required UsageType PreferredUsageType { get; init; }
    public ProfessionalType? ProfessionalType { get; init; }
    public DateTimeOffset? OnboardingCompletedAt { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }

    public const string ClerkProvider = "Clerk";
}

public sealed class Organization
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required Guid CreatedByAccountId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
}

public sealed class OrganizationMember
{
    public required Guid Id { get; init; }
    public required Guid OrganizationId { get; init; }
    public required Guid AccountId { get; init; }
    public required OrganizationRole Role { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }

    public bool IsCurrent => RevokedAt is null;
}

public sealed class OrganizationInvitation
{
    public required Guid Id { get; init; }
    public required Guid OrganizationId { get; init; }
    public required string EmailNormalized { get; init; }
    public required OrganizationRole Role { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public required Guid InvitedByAccountId { get; init; }
    public Guid? AcceptedByAccountId { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public bool IsOpen(DateTimeOffset now) =>
        RevokedAt is null && AcceptedByAccountId is null && ExpiresAt > now;
}

public sealed class CaseAccessGrant
{
    public required Guid Id { get; init; }
    public required Guid PropertyCaseId { get; init; }
    public Guid? AccountId { get; init; }
    public Guid? OrganizationId { get; init; }
    public required CaseAccessGrantRole Role { get; init; }
    public required Guid GrantedByAccountId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }

    public bool IsCurrent => RevokedAt is null;
}

public sealed class SecurityAuditEvent
{
    public required Guid Id { get; init; }
    public required DateTimeOffset At { get; init; }
    public Guid? ActorAccountId { get; init; }
    public required SecurityAuditAction Action { get; init; }
    public Guid? PropertyCaseId { get; init; }
    public Guid? OrganizationId { get; init; }
    public Guid? TargetAccountId { get; init; }
    public string? CorrelationId { get; init; }
}
