using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Mawid.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Mawid.Infrastructure.Identity;

/// <summary>
/// Guest manage token: <c>Base64Url(HMACSHA256(key, appointmentId))</c>. Nothing is stored; verification
/// recomputes the token and compares in constant time.
/// </summary>
public sealed class ManageTokenService(IOptions<SecurityOptions> options) : IManageTokenService
{
    private readonly byte[] _key = options.Value.ManageTokenKeyBytes;

    public string Create(Guid appointmentId) =>
        Base64Url.EncodeToString(HMACSHA256.HashData(_key, appointmentId.ToByteArray()));

    public bool Verify(Guid appointmentId, string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(Create(appointmentId));
        var provided = Encoding.UTF8.GetBytes(token);
        return CryptographicOperations.FixedTimeEquals(expected, provided);
    }
}
