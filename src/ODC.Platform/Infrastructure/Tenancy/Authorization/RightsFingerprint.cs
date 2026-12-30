using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// One digest of everything that decides what a person sees in an organization: their access and permissions there, the units
/// and organizations each permission reaches, whom they stand in for and the security stamp of the account. A file made in
/// the background is given only while the digest is the one it was made with, so a right taken away meanwhile takes the file
/// away as well. It is worked out only in a scope of <c>OrganizationScopes.RunAsPersonAsync</c>, whose rights come
/// from the databases, never from a token or a cache.
/// </summary>
/// <param name="user">The person.</param>
/// <param name="organization">The organization.</param>
/// <param name="scope">Resolves how far a permission reaches.</param>
/// <param name="master">The master database.</param>
/// <param name="standIns">Who tells of the absent people one stands in for.</param>
internal sealed class RightsFingerprint(ICurrentUser user, OrganizationContext organization, IAccessScope scope, MasterDbContext master, IEnumerable<IStandIns> standIns)
{
    /// <summary>
    /// Works the digest out.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digest in hexadecimal.</returns>
    public async Task<string> ComputeAsync(CancellationToken cancellationToken)
    {
        var userId = user.Id ?? throw new InvalidOperationException("The rights are those of a person; nobody is signed in.");
        var text = new StringBuilder("ODC-RIGHTS-1\n");
        text.Append(CultureInfo.InvariantCulture, $"{organization.Require().Id:N} {userId:N} {organization.Access}\n");
        foreach (var permission in user.Permissions.Order(StringComparer.Ordinal))
        {
            text.Append(permission).Append(" units");
            Append(text, await scope.GetUnitScopeAsync(permission, cancellationToken));
            var administration = await scope.GetAdministrationScopeAsync(permission, cancellationToken);
            text.Append(administration.IsCabinetWide ? " cabinet" : " organizations");
            Append(text, administration.Units ?? new HashSet<Guid>());
            text.Append('\n');
        }

        text.Append("for");
        foreach (var source in standIns)
        {
            Append(text, await source.FindAsync(userId, cancellationToken));
        }

        var stamp = await master.Users.AsNoTracking().Where(u => u.Id == userId).Select(static u => u.SecurityStamp).FirstOrDefaultAsync(cancellationToken);
        text.Append('\n').Append(JwtTokenService.StampFingerprint(stamp));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>
    /// Adds identifiers in an order of their own.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="ids">The identifiers.</param>
    private static void Append(StringBuilder text, IEnumerable<Guid> ids)
    {
        foreach (var id in ids.Order())
        {
            text.Append(CultureInfo.InvariantCulture, $" {id:N}");
        }
    }
}
