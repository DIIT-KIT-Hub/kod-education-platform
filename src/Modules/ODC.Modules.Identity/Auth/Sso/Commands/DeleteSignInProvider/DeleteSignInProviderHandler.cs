using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.DeleteSignInProvider;

/// <summary>
/// Deletes the provider, its domains and the links of the accounts to it.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="providers">What the slices of the providers share.</param>
internal sealed class DeleteSignInProviderHandler(MasterDbContext db, SignInProviders providers) : IRequestHandler<DeleteSignInProviderCommand, Result<Guid>>
{
    /// <inheritdoc />
    public Task<Result<Guid>> HandleAsync(DeleteSignInProviderCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync(() => providers.RunAsync<Guid>(
            async ct =>
            {
                if (await providers.LoadAsync(request.Id, ct) is not { } provider)
                {
                    return Error.NotFound();
                }

                var unlinked = await providers.UnlinkAsync(provider, all: true, ct);
                db.IdentityProviders.Remove(provider);
                await providers.SaveAsync(provider, provider.Kind == IdentityProviderKind.Directory ? AuditActions.LdapProviderDeleted : AuditActions.SsoProviderDeleted, unlinked, ct);
                return provider.Id;
            },
            cancellationToken));
    }
}
