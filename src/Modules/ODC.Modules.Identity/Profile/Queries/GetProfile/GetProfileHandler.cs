using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.GetProfile;

/// <summary>
/// Reads the profile.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="permissions">Resolves effective permissions.</param>
internal sealed class GetProfileHandler(ProfileAccount account, IIdentityService identity, IPermissionResolver permissions) : IRequestHandler<GetProfileQuery, Result<ProfileDto>>
{
    /// <inheritdoc />
    public async Task<Result<ProfileDto>> HandleAsync(GetProfileQuery request, CancellationToken cancellationToken)
    {
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var positions = await account.GetPositionsAsync(cancellationToken);
        var effective = await permissions.GetEffectivePermissionsAsync(user.Id, cancellationToken);
        var definitions = Permissions.All.Where(p => effective.Contains(p.Code)).ToList();
        return new ProfileDto(
            user.Id,
            user.FullName,
            user.LastName,
            user.FirstName,
            user.MiddleName,
            user.Email!,
            user.PhoneNumber,
            positions
                .Select(static p => new PositionDto(p.UnitId, p.UnitName, p.RoleId, StoredText.Display(p.RoleName) ?? p.RoleName, p.Title, p.IsPrimary))
                .ToList(),
            [.. definitions.Select(static d => d.Module).Distinct().Order()],
            [.. definitions.Select(PermissionDto.From)],
            user.TwoFactorEnabled,
            await identity.CountRecoveryCodesAsync(user),
            user.CreatedAt,
            user.LastSignInAt,
            user.Language,
            user.PhotoId,
            await account.CanEditPersonalDataAsync(positions, cancellationToken),
            user.TaxNumber,
            user.TaxNumber is not null && user.TaxNumberConfirmedAt is not null,
            account.CanEditTaxNumber,
            user.EmailConfirmed);
    }
}
