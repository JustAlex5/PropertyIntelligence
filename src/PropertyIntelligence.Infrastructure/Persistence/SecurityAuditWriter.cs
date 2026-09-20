using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Domain.Identity;
using PropertyIntelligence.Infrastructure.Persistence.Entities;

namespace PropertyIntelligence.Infrastructure.Persistence;

public sealed class SecurityAuditWriter(PropertyIntelligenceDbContext db) : ISecurityAudit
{
    public async Task WriteAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        db.SecurityAuditEvents.Add(new SecurityAuditEventEntity
        {
            Id = auditEvent.Id,
            At = auditEvent.At,
            ActorAccountId = auditEvent.ActorAccountId,
            Action = auditEvent.Action.ToString(),
            PropertyCaseId = auditEvent.PropertyCaseId,
            OrganizationId = auditEvent.OrganizationId,
            TargetAccountId = auditEvent.TargetAccountId,
            CorrelationId = auditEvent.CorrelationId
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
