namespace PropertyIntelligence.Api.Contracts;

public sealed class CreatePropertyCaseRequest
{
    public AddressRequest Address { get; set; } = new();
    public SellerRequest Seller { get; set; } = new();
    public Guid? OrganizationId { get; set; }
}

public sealed class CreateOrganizationRequest
{
    public string Name { get; set; } = "";
}

public sealed class InviteMemberRequest
{
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
}

public sealed class AcceptInvitationRequest
{
    public string Token { get; set; } = "";
}

public sealed class GrantCaseAccessRequest
{
    public Guid? AccountId { get; set; }
    public Guid? OrganizationId { get; set; }
    public string Role { get; set; } = "";
}

public sealed class UpdateAccountRequest
{
    public string PreferredUsageType { get; set; } = "";
    public string? ProfessionalType { get; set; }
}

public sealed class UpdateOrganizationBrandingRequest
{
    public string? DisplayName { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FooterText { get; set; }
    public string? ProfessionalRegistrationText { get; set; }
}

public sealed class AddressRequest
{
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public string HouseNumber { get; set; } = "";
}

public sealed class SellerRequest
{
    public string Name { get; set; } = "";
}

public sealed class IngestEvidenceRequest
{
    public string FixtureId { get; set; } = "";
}

public sealed class ValidateCadastralParcelRequest
{
    public string Gush { get; set; } = "";
    public string? GushSuffix { get; set; }
    public string Parcel { get; set; } = "";
}

public sealed class CreateClaimRequest
{
    public string ClaimType { get; set; } = "";
    public string Statement { get; set; } = "";
    public string? SubjectHint { get; set; }
    public string? AssertedBy { get; set; }
}

public sealed class ErrorResponse
{
    public ErrorBody Error { get; set; } = new();
}

public sealed class ErrorBody
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
}
