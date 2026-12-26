using System.Buffers.Text;
using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Identity;

/// <summary>ASP.NET Core Identity behind the <see cref="IIdentityService"/> port.</summary>
public sealed class IdentityService(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    TimeProvider clock) : IIdentityService
{
    public async Task<Result<AuthUser>> RegisterAsync(
        string email, string password, string fullName, CancellationToken cancellationToken)
    {
        await EnsureOwnerRoleAsync();

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            FullName = fullName,
            CreatedAtUtc = clock.UtcNowSeconds(),
        };

        IdentityResult created;
        try
        {
            created = await users.CreateAsync(user, password);
        }
        catch (DbUpdateException)
        {
            // Two registrations raced past the uniqueness check; the unique index decided.
            return Errors.EmailTaken();
        }

        if (!created.Succeeded)
        {
            return MapErrors(created);
        }

        var inRole = await users.AddToRoleAsync(user, Roles.Owner);
        if (!inRole.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not assign the Owner role: {string.Join(", ", inRole.Errors.Select(e => e.Code))}");
        }

        return ToAuthUser(user);
    }

    public async Task<Result<AuthUser>> ValidateCredentialsAsync(
        string email, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            // Same answer as a wrong password so accounts cannot be enumerated.
            return Errors.InvalidCredentials();
        }

        if (await users.IsLockedOutAsync(user))
        {
            return Errors.AccountLocked();
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return await users.IsLockedOutAsync(user) ? Errors.AccountLocked() : Errors.InvalidCredentials();
        }

        await users.ResetAccessFailedCountAsync(user);
        return ToAuthUser(user);
    }

    public async Task<AuthUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : ToAuthUser(user);
    }

    public async Task<PasswordResetTicket?> CreatePasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            return null;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        return new PasswordResetTicket(ToAuthUser(user), $"{Base64Url.EncodeToString(user.Id.ToByteArray())}.{token}");
    }

    public async Task<Result<AuthUser>> ResetPasswordAsync(
        string token, string newPassword, CancellationToken cancellationToken)
    {
        if (!TryReadUserId(token, out var userId, out var identityToken)
            || await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return Errors.ResetTokenInvalid();
        }

        var reset = await users.ResetPasswordAsync(user, identityToken, newPassword);
        if (!reset.Succeeded)
        {
            // A concurrency failure means a parallel request already used this token.
            return reset.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.InvalidToken)
                                             or nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Errors.ResetTokenInvalid()
                : Errors.Validation("newPassword", string.Join(" ", reset.Errors.Select(e => e.Description)));
        }

        // The owner proved access to the mailbox: earlier failed sign-ins must not keep them out.
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return ToAuthUser(user);
    }

    private static bool TryReadUserId(string token, out Guid userId, out string identityToken)
    {
        userId = Guid.Empty;
        identityToken = string.Empty;
        var dot = token.IndexOf('.');
        Span<byte> id = stackalloc byte[16];
        if (dot < 0 || !Base64Url.IsValid(token.AsSpan(0, dot), out var length) || length != id.Length
            || !Base64Url.TryDecodeFromChars(token.AsSpan(0, dot), id, out _))
        {
            return false;
        }

        userId = new Guid(id);
        identityToken = token[(dot + 1)..];
        return true;
    }

    private async Task EnsureOwnerRoleAsync()
    {
        if (!await roles.RoleExistsAsync(Roles.Owner))
        {
            await roles.CreateAsync(new IdentityRole<Guid>(Roles.Owner) { Id = Guid.CreateVersion7() });
        }
    }

    private static AuthUser ToAuthUser(ApplicationUser user) => new(user.Id, user.Email!, user.FullName);

    private static Error MapErrors(IdentityResult result)
    {
        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                                       or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return Errors.EmailTaken();
        }

        var passwordErrors = result.Errors
            .Where(e => e.Code.StartsWith("Password", StringComparison.Ordinal))
            .Select(e => e.Description)
            .ToArray();
        return passwordErrors.Length > 0
            ? Errors.Validation(new Dictionary<string, string[]> { ["password"] = passwordErrors })
            : Errors.Validation("email", string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
