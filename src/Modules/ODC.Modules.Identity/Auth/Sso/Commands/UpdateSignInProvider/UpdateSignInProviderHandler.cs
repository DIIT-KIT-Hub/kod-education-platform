using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Ldap.Domain;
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
/// and the secret is asked for again: the former one is never sent to an address it was not given for. The identifiers of a
/// directory are its own whatever account reads them, so there only another host drops the links; those of a SAML provider are
/// other ones when it has another name or the cabinet reads them from another attribute. Another certificate drops none: a
/// provider renews it.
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
            var found = await db.IdentityProviders.AsNoTracking()
                .Include(static p => p.Domains)
                .Where(p => p.Id == id)
                .Select(static p => new { Provider = p, Version = EF.Property<uint>(p, Revisions.Version) })
                .FirstOrDefaultAsync(cancellationToken);
            if (found is null)
            {
                return Error.NotFound();
            }

            // Before the provider is asked: nothing goes out for a form that is refused anyway.
            if (Revisions.IsStale(request.Revision, Revisions.Of(found.Version)))
            {
                return Error.Concurrency();
            }

            if (await CheckAsync(request, found.Provider, cancellationToken) is { } refusal)
            {
                return refusal;
            }

            return await providers.RunAsync<Guid>(ct => ChangeAsync(request, ct), cancellationToken);
        });
    }

    /// <summary>
    /// Whether the links of the former settings lead to other people now.
    /// </summary>
    /// <param name="provider">The provider as it becomes.</param>
    /// <param name="address">Its former address.</param>
    /// <param name="clientId">Its former client identifier.</param>
    /// <param name="subjectAttribute">The attribute its identifiers of people were read from.</param>
    /// <returns>The result.</returns>
    private static bool HasOtherPeople(IdentityProvider provider, string address, string clientId, string? subjectAttribute)
        => provider.Kind == IdentityProviderKind.Directory
            ? LdapServer.Find(provider.Issuer)?.Host != LdapServer.Find(address)?.Host
            : provider.Issuer != address || provider.ClientIdentifier != clientId || provider.SamlSubjectAttribute != subjectAttribute;

    /// <summary>
    /// Asks the provider when what people sign in with changes. A directory is asked with its password; one that is switched
    /// off is not asked, so it can be switched off after the operator took its host away.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="next">A copy of the provider, changed here and never saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckAsync(UpdateSignInProviderCommand request, IdentityProvider next, CancellationToken cancellationToken)
    {
        var (wasEnabled, address, account) = (next.IsEnabled, next.Issuer, next.ClientIdentifier);
        next.Set(request.Name, request.Issuer, request.ClientId, request.Domains, request.IsEnabled, request.Directory, request.Saml);
        if ((next.IsEnabled || next.Issuer != address) && providers.CheckHost(next) is { Error: { } forbidden })
        {
            return forbidden;
        }

        var isDirectory = next.Kind == IdentityProviderKind.Directory;
        if (!next.IsEnabled || !SignInProviders.HasSecret(next.Kind) || (wasEnabled && next.Issuer == address && !isDirectory))
        {
            return null;
        }

        var typed = SignInProviders.ReadSecret(request.ClientSecret, next.Kind);
        if (typed is null && (next.Issuer != address || next.ClientIdentifier != account))
        {
            return SignInProviders.SecretRequired(next.Kind);
        }

        // An OpenID Connect provider is asked for its public document alone. A stored password that cannot be read is asked for.
        var secret = typed ?? (isDirectory ? secrets.Read(next) : string.Empty);
        return secret is null ? SignInProviders.SecretRequired(next.Kind) : (await providers.CheckAsync(next, secret, cancellationToken)).Error;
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

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, provider)))
        {
            return Error.Concurrency();
        }

        var (issuer, clientId, subjectAttribute, name) = (provider.Issuer, provider.ClientIdentifier, provider.SamlSubjectAttribute, provider.Name);
        provider.Set(request.Name, request.Issuer, request.ClientId, request.Domains, request.IsEnabled, request.Directory, request.Saml);
        var isAnother = provider.Issuer != issuer || provider.ClientIdentifier != clientId;
        if (SignInProviders.HasSecret(provider.Kind))
        {
            if (SignInProviders.ReadSecret(request.ClientSecret, provider.Kind) is { } secret)
            {
                provider.SetSecret(secrets.Protect(provider, secret));
            }
            else if (isAnother)
            {
                return SignInProviders.SecretRequired(provider.Kind);
            }
        }

        var unlinked = await providers.UnlinkAsync(provider, HasOtherPeople(provider, issuer, clientId, subjectAttribute), cancellationToken);
        if (provider.Name != name)
        {
            var (login, renamed) = (provider.LoginProvider, provider.Name);
            await db.UserLogins.Where(l => l.LoginProvider == login).ExecuteUpdateAsync(s => s.SetProperty(static l => l.ProviderDisplayName, renamed), cancellationToken);
        }

        await providers.SaveAsync(provider, provider.Kind == IdentityProviderKind.Directory ? AuditActions.LdapProviderUpdated : AuditActions.SsoProviderUpdated, unlinked, cancellationToken);
        return provider.Id;
    }
}
