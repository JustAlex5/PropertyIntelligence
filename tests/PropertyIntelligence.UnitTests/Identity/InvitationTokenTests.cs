using PropertyIntelligence.Application.Identity;

namespace PropertyIntelligence.UnitTests.Identity;

public sealed class InvitationTokenTests
{
    [Fact]
    public void Hash_is_deterministic_and_does_not_equal_the_raw_secret()
    {
        var raw = InvitationToken.CreateRaw();
        Assert.NotEqual(raw, InvitationToken.Hash(raw));
        Assert.Equal(InvitationToken.Hash(raw), InvitationToken.Hash(raw));
        Assert.NotEqual(InvitationToken.Hash(raw), InvitationToken.Hash(InvitationToken.CreateRaw()));
    }
}
