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
