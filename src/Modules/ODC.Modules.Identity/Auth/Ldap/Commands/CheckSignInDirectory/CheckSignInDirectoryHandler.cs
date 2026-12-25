using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;

/// <summary>
/// Checks the connection to a directory. The saved password goes only where it was given for: another address or another
/// account needs it typed again.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="secrets">Reads the saved password.</param>
/// <param name="probe">Asks the directory.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="currentUser">The administrator.</param>
internal sealed class CheckSignInDirectoryHandler(MasterDbContext db, SsoSecrets secrets, DirectoryProbe probe, IAuditLogger audit, ICurrentUser currentUser)
    : IRequestHandler<CheckSignInDirectoryCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(CheckSignInDirectoryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync(async () =>
        {
            var address = IdentityProvider.AddressOf(request.Address, IdentityProviderKind.Directory);
            var name = request.BindDn.Trim();
            if (await FindPasswordAsync(request, address, name, cancellationToken) is not { Length: > 0 } password)
            {
                return SignInProviders.SecretRequired(IdentityProviderKind.Directory);
            }

            var result = await probe.CheckAsync(address, new LdapAccount(name, password), request.Directory, cancellationToken);
            await audit.WriteAsync(AuditActions.LdapProviderChecked, currentUser.Id, currentUser.DisplayName, $"{address}: {(result.IsSuccess ? "успішно" : result.Error.Code)}", CancellationToken.None);
            return result;
        });
    }

    /// <summary>
    /// The password to check with: the typed one, else the saved one of the very same directory and account.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="address">The address as it is kept.</param>
    /// <param name="name">The name of the service account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The password, or <see langword="null"/>.</returns>
    private async Task<string?> FindPasswordAsync(CheckSignInDirectoryCommand request, string address, string name, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(request.Password) || request.ProviderId is not { } id)
        {
            return request.Password;
        }

        var saved = await db.IdentityProviders.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.Kind == IdentityProviderKind.Directory && p.Issuer == address && p.ClientIdentifier == name, cancellationToken);
        return saved is null ? null : secrets.Read(saved);
    }
}
