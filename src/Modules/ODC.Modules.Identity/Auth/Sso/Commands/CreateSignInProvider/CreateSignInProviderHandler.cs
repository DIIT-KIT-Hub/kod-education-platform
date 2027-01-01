using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CreateSignInProvider;

/// <summary>
/// Checks the provider, asks it when people are to use it at once, and saves it with its secret encrypted.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="providers">What the slices of the providers share.</param>
/// <param name="secrets">Encrypts the secret.</param>
internal sealed class CreateSignInProviderHandler(MasterDbContext db, SignInProviders providers, SsoSecrets secrets) : IRequestHandler<CreateSignInProviderCommand, Result<Guid>>
{
    /// <inheritdoc />
    public Task<Result<Guid>> HandleAsync(CreateSignInProviderCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var provider = new IdentityProvider(request.Name, request.Issuer, request.ClientId, request.Domains, request.IsEnabled, request.Directory, request.Saml);
            var hasSecret = SignInProviders.HasSecret(provider.Kind);
            var secret = hasSecret ? SignInProviders.ReadSecret(request.ClientSecret, provider.Kind) : string.Empty;
            if (secret is null)
            {
                return SignInProviders.SecretRequired(provider.Kind);
            }

            if (providers.CheckHost(provider) is { Error: { } forbidden })
            {
                return forbidden;
            }

            if (hasSecret)
            {
                provider.SetSecret(secrets.Protect(provider, secret));
            }

            if (provider.IsEnabled && await providers.CheckAsync(provider, secret, cancellationToken) is { Error: { } refusal })
            {
                return refusal;
            }

            return await providers.RunAsync<Guid>(
                async ct =>
                {
                    if (await db.IdentityProviders.CountAsync(ct) >= IdentityProvider.MaxProviders)
                    {
                        return Error.Conflict(Texts.T("Можна мати не більше {0} провайдерів входу. Видаліть непотрібного.", IdentityProvider.MaxProviders), SignInProviders.LimitCode);
                    }

                    db.IdentityProviders.Add(provider);
                    await providers.SaveAsync(provider, provider.Kind == IdentityProviderKind.Directory ? AuditActions.LdapProviderCreated : AuditActions.SsoProviderCreated, 0, ct);
                    return provider.Id;
                },
                cancellationToken);
        });
    }
}
