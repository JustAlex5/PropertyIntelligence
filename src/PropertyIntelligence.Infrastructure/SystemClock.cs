using PropertyIntelligence.Application.Abstractions;

namespace PropertyIntelligence.Infrastructure;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
