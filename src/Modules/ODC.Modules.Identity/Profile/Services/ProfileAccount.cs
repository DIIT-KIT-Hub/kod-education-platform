using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// The current user's account as the profile slices load and change it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="context">The organization of the request.</param>
internal sealed class ProfileAccount(MasterDbContext db, ICurrentUser currentUser, IAccessScope accessScope, PositionDirectory directory, OrganizationContext context)
{
    /// <summary>
    /// Gets a value indicating whether the user may enter or change their own taxpayer number (РНОКПП) in the profile:
    /// whoever may change every account as a whole in the user card, a platform administrator (<c>administration.all</c>:
    /// the number is checked against every account). Everyone else asks an administrator, who enters it in the card;
    /// the signing slices name the profile in their refusal only to those who may (<c>SignerTaxNumbers</c>).
    /// </summary>
    public bool CanEditTaxNumber => currentUser.Has(Permissions.Administration.AllOrganizations);

    /// <summary>
    /// The refusal of one passkey too many.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooManyPasskeys()
        => Error.Conflict(Texts.T("Можна мати не більше {0} ключів доступу. Видаліть непотрібний.", Passkey.MaxPerAccount));

    /// <summary>
    /// Re-issues the token cookies of this browser after a change the access token carries (name, e-mail, photo,
    /// security stamp). It keeps <c>auth_time</c>, so the absolute session lifetime is not extended. The sign-in goes on
    /// only under the security stamp the request was authenticated under or one its own change set on top of it (review
    /// R1-Z01): after an administrator's reset or "end all sessions" meanwhile nothing is issued and the browser's cookies
    /// stay as they are (<c>JwtAuthenticationHandler</c>).
    /// </summary>
    /// <param name="principal">The signed-in user.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <returns>A task that completes when the cookies are written.</returns>
    public static async Task RefreshSignInAsync(System.Security.Claims.ClaimsPrincipal principal, UserManager<User> userManager, SignInManager<User> signInManager)
    {
        if (await userManager.GetUserAsync(principal) is { } user)
        {
            await signInManager.RefreshSignInAsync(user);
        }
    }

    /// <summary>
    /// The positions of the current user, the primary one first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The positions.</returns>
    public async Task<List<HeldPosition>> GetPositionsAsync(CancellationToken cancellationToken)
        => currentUser.Id is { } me ? await directory.GetAllAsync(me, cancellationToken) : [];

    /// <summary>
    /// Loads the tracked current user without related data.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The user or <see langword="null"/>.</returns>
    public async Task<User?> LoadAsync(CancellationToken cancellationToken)
        => currentUser.Id is { } me ? await db.Users.FirstOrDefaultAsync(u => u.Id == me, cancellationToken) : null;

    /// <summary>
    /// Determines whether the user may change own name and e-mail: like in the user administration, only an
    /// administrator of users whose scope covers every position of the account (a system administrator always).
    /// </summary>
    /// <param name="positions">The current user's positions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanEditPersonalDataAsync(IReadOnlyCollection<HeldPosition> positions, CancellationToken cancellationToken)
    {
        if (!currentUser.Has(Permissions.Users.Manage))
        {
            return false;
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        if (scope.IsCabinetWide)
        {
            return true;
        }

        // Positions in other organizations live in their databases: the master's memberships tell whether the account
        // belongs to this organization alone.
        var here = context.Require().Id;
        var me = currentUser.Id;
        return scope.Covers([.. positions.Select(static p => p.UnitId)])
            && !await db.Memberships.AnyAsync(m => m.UserId == me && m.OrganizationId != here, cancellationToken);
    }
}
