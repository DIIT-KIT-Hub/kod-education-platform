using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;

/// <summary>
/// Changes a provider. With another issuer or client its identifiers of people may be other people's, so every link goes,
/// and the secret is asked for again: the former one is never sent to an address it was not given for.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="providers">What the slices of the providers share.</param>
/// <param name="secrets">Encrypts the secret.</param>
internal sealed class UpdateSignInProviderHandler(MasterDbContext db, SignInProviders providers, SsoSecrets secrets) : IRequestHandler<UpdateSignInProviderCommand, Result<Guid>>
{
    /// <inheritdoc />
    public Task<Result<Guid>> HandleAsync(UpdateSignInProviderCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var id = request.Id;
            var before = await db.IdentityProviders.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (before is null)
            {
                return Error.NotFound();
            }

            var issuer = ProviderAddress.NormalizeIssuer(request.Issuer);
            if (request.IsEnabled && (!before.IsEnabled || before.Issuer != issuer) && await providers.CheckAsync(issuer, cancellationToken) is { Error: { } refusal })
            {
                return refusal;
            }

            return await providers.RunAsync<Guid>(ct => ChangeAsync(request, ct), cancellationToken);
        });
    }

    /// <summary>
    /// Changes the provider inside the transaction.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier, or a refusal.</returns>
    private async Task<Result<Guid>> ChangeAsync(UpdateSignInProviderCommand request, CancellationToken cancellationToken)
    {
        if (await providers.LoadAsync(request.Id, cancellationToken) is not { } provider)
        {
            return Error.NotFound();
        }

        var (issuer, clientId, name) = (provider.Issuer, provider.ClientIdentifier, provider.Name);
        provider.Set(request.Name, request.Issuer, request.ClientId, request.Domains, request.IsEnabled);
        var isAnother = provider.Issuer != issuer || provider.ClientIdentifier != clientId;
        if (request.ClientSecret?.Trim() is { Length: > 0 } secret)
        {
            provider.SetSecret(secrets.Protect(provider.Id, secret));
        }
        else if (isAnother)
        {
            return SignInProviders.SecretRequired();
        }

        var unlinked = await providers.UnlinkAsync(provider, isAnother, cancellationToken);
        if (provider.Name != name)
        {
            var (login, renamed) = (provider.LoginProvider, provider.Name);
            await db.UserLogins.Where(l => l.LoginProvider == login).ExecuteUpdateAsync(s => s.SetProperty(static l => l.ProviderDisplayName, renamed), cancellationToken);
        }

        await providers.SaveAsync(provider, AuditActions.SsoProviderUpdated, unlinked, cancellationToken);
        return provider.Id;
    }
}
