using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;

namespace Mawid.Application.Services;

/// <summary>Resolves the signed-in owner's business server-side (one lookup per request scope).</summary>
public sealed class CurrentBusinessAccessor(ICurrentUser currentUser, IBusinessRepository businesses)
    : ICurrentBusinessAccessor
{
    private Business? _business;

    public async Task<Result<Business>> GetBusinessAsync(CancellationToken cancellationToken)
    {
        if (_business is not null)
        {
            return _business;
        }

        if (currentUser.UserId is not { } userId)
        {
            return Errors.Unauthorized();
        }

        var business = await businesses.GetByOwnerAsync(userId, cancellationToken);
        if (business is null)
        {
            return Errors.BusinessRequired();
        }

        _business = business;
        return business;
    }
}
