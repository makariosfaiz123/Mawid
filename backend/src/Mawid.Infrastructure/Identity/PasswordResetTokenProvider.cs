using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Mawid.Infrastructure.Identity;

/// <summary>
/// Reset token: <c>Base64Url(expiry || HMACSHA256(key, purpose || userId || expiry || securityStamp))</c>.
/// Nothing is stored. Changing the password changes the security stamp, which makes every earlier token useless,
/// so a token works once. Identity's default provider is not used because it depends on Data Protection keys,
/// which the host may lose on a restart, and on the system clock instead of <see cref="TimeProvider"/>.
/// </summary>
public sealed class PasswordResetTokenProvider(IOptions<SecurityOptions> options, TimeProvider clock)
    : IUserTwoFactorTokenProvider<ApplicationUser>
{
    public const string ProviderName = "MawidPasswordReset";
    private const int ExpiryBytes = sizeof(long);
    private const int TokenBytes = ExpiryBytes + HMACSHA256.HashSizeInBytes;

    private readonly byte[] _key = options.Value.ManageTokenKeyBytes;

    public async Task<string> GenerateAsync(string purpose, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var expires = clock.GetUtcNow().Add(PasswordResetOptions.Lifetime).ToUnixTimeSeconds();
        var token = new byte[TokenBytes];
        BinaryPrimitives.WriteInt64BigEndian(token, expires);
        Sign(purpose, user.Id, expires, await manager.GetSecurityStampAsync(user)).CopyTo(token, ExpiryBytes);
        return Base64Url.EncodeToString(token);
    }

    public async Task<bool> ValidateAsync(
        string purpose, string token, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var bytes = new byte[TokenBytes];
        if (!Base64Url.IsValid(token, out var length) || length != TokenBytes
            || !Base64Url.TryDecodeFromChars(token, bytes, out _))
        {
            return false;
        }

        var expires = BinaryPrimitives.ReadInt64BigEndian(bytes);
        var expected = Sign(purpose, user.Id, expires, await manager.GetSecurityStampAsync(user));
        return CryptographicOperations.FixedTimeEquals(expected, bytes.AsSpan(ExpiryBytes))
               && clock.GetUtcNow().ToUnixTimeSeconds() < expires;
    }

    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        Task.FromResult(false);

    // The text prefix keeps these signatures apart from guest manage tokens, which use the same key.
    private byte[] Sign(string purpose, Guid userId, long expires, string securityStamp) => HMACSHA256.HashData(
        _key, Encoding.UTF8.GetBytes($"mawid-identity|{purpose}|{userId:N}|{expires}|{securityStamp}"));
}
