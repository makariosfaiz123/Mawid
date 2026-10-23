using Mawid.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace Mawid.UnitTests.Infrastructure;

public sealed class ManageTokenServiceTests
{
    private static ManageTokenService Create(string key = "manage-key-manage-key-manage-key-123") =>
        new(Options.Create(new SecurityOptions { ManageTokenKey = key }));

    [Fact]
    public void A_created_token_verifies_for_its_appointment()
    {
        var service = Create();
        var id = Guid.NewGuid();

        var token = service.Create(id);

        service.Verify(id, token).ShouldBeTrue();
        service.Create(id).ShouldBe(token); // deterministic: nothing is stored
    }

    [Fact]
    public void The_token_is_base64url_without_padding()
    {
        var token = Create().Create(Guid.NewGuid());

        token.Length.ShouldBe(43); // 32-byte HMAC
        token.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_').ShouldBeTrue();
    }

    [Fact]
    public void A_tampered_token_is_rejected()
    {
        var service = Create();
        var id = Guid.NewGuid();
        var token = service.Create(id);
        var tampered = (token[0] == 'A' ? 'B' : 'A') + token[1..];

        service.Verify(id, tampered).ShouldBeFalse();
        service.Verify(id, token + "x").ShouldBeFalse();
        service.Verify(id, token[..^1]).ShouldBeFalse();
    }

    [Fact]
    public void A_token_for_another_appointment_is_rejected()
    {
        var service = Create();

        service.Verify(Guid.NewGuid(), service.Create(Guid.NewGuid())).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_tokens_are_rejected(string? token)
    {
        Create().Verify(Guid.NewGuid(), token).ShouldBeFalse();
    }

    [Fact]
    public void Rotating_the_key_invalidates_outstanding_links()
    {
        var id = Guid.NewGuid();
        var token = Create("key-one-key-one-key-one-key-one-123").Create(id);

        Create("key-two-key-two-key-two-key-two-123").Verify(id, token).ShouldBeFalse();
    }
}
