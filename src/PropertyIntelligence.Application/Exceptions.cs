namespace PropertyIntelligence.Application;

public sealed class NotFoundException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class ConflictException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class UnprocessableException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class ForbiddenException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
