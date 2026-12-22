using System.Security.Claims;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Localization;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the request pipeline chooses the organization of a request

namespace ODC.Platform.Infrastructure.Tenancy.Routing;

/// <summary>
/// Chooses the organization of a request after the sign-in is known: the one of the address (<c>/o/{code}</c>) or the
/// person's default one (the earliest membership; for a platform administrator without memberships, the first
/// organization). Decides why the person may act there (<see cref="OrganizationAccess"/>) and replaces the permissions of
/// the request with those of that organization (<see cref="OrganizationPermissions"/>), so the permission policies and
/// <c>ICurrentUser</c> work per organization. The platform-wide permissions of the access token are held to the database
/// first: a changing request reads them, a read uses what was read within a minute, so a power taken away is gone before
/// the token is. An unknown or suspended organization answers 404 — to someone who is signed in;
/// anybody else gets the answer of an existing one.
/// </summary>
/// <param name="next">The next middleware.</param>
public sealed class OrganizationMiddleware(RequestDelegate next)
{
    /// <summary>
    /// The request item with the <see cref="OrganizationContext"/> of the request (the SignalR connection made by the
    /// request keeps it, see <see cref="OrganizationHubFilter"/>).
    /// </summary>
    public const string ContextItem = "odc.organization";

    /// <summary>
    /// The request item with the permissions of the access token (every organization of the person), for the work a
    /// request does in another organization (<see cref="OrganizationScopes"/>).
    /// </summary>
    public const string TokenPermissionsItem = "odc.token-permissions";

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="registry">The registry of organizations.</param>
    /// <param name="organization">The organization of the request.</param>
    /// <param name="memberships">The memberships of people.</param>
    /// <param name="cache">The access cache.</param>
    /// <param name="schema">The schema the organizations' databases must have.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context, OrganizationRegistry registry, OrganizationContext organization, Memberships memberships, AccessCache cache, OrganizationSchema schema)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(memberships);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(schema);
        var cancellationToken = context.RequestAborted;
        context.Items[ContextItem] = organization;

        var user = context.User;
        Organization? chosen = null;
        if (context.Items[OrganizationPathMiddleware.CodeItem] is string code)
        {
            chosen = await registry.FindByCodeAsync(code, cancellationToken);
            if (user.UserId is null && (chosen is not { IsActive: true } || !schema.IsCurrent(chosen)))
            {
                // Nobody signed in learns which codes exist (audit TEN-09): the request goes on as at the address of an
                // organization that does, so the API asks for a sign-in and the sign-in itself works.
                await next(context);
                return;
            }

            if (chosen is not { IsActive: true })
            {
                await Results.Problem(Texts.T("Організацію не знайдено."), statusCode: StatusCodes.Status404NotFound, extensions: new Dictionary<string, object?> { ["code"] = "organization_not_found" })
                    .ExecuteAsync(context);
                return;
            }

            if (!schema.IsCurrent(chosen))
            {
                await UnavailableAsync(context);
                return;
            }
        }

        if (user.UserId is not { } userId)
        {
            if (chosen is not null)
            {
                organization.Enter(chosen, OrganizationAccess.Anonymous);
            }

            await next(context);
            return;
        }

        var token = user.FindAll(AppClaimTypes.Permission).Select(static c => c.Value).ToHashSet(StringComparer.Ordinal);
        await DropLostPlatformWideAsync(context, userId, token, cache);
        var platform = OrganizationPermissions.IsPlatformAdministrator(token);
        var mine = await memberships.GetMembershipsAsync(userId, cancellationToken);
        if (chosen is null)
        {
            var all = await registry.GetAllAsync(cancellationToken);
            chosen = mine.Select(id => all.FirstOrDefault(o => o.Id == id)).FirstOrDefault(o => o is { IsActive: true } && schema.IsCurrent(o))
                ?? (platform ? all.FirstOrDefault(o => o.IsActive && schema.IsCurrent(o)) : null);
        }

        // The token's own permissions (every organization) stay with the request: work it does in another organization
        // (OrganizationScopes) is given the person's permissions there.
        context.Items[TokenPermissionsItem] = token;
        HashSet<string> effective;
        if (chosen is null)
        {
            effective = OrganizationPermissions.Effective(OrganizationAccess.Anonymous, token, new HashSet<string>());
        }
        else
        {
            effective = await EnterAsync(context.RequestServices, chosen, userId, token, cancellationToken);
            if (organization.Access == OrganizationAccess.Platform)
            {
                // What a platform administrator creates there points at their profile copy.
                await context.RequestServices.GetRequiredService<ExternalParticipants>().EnsurePresentAsync(userId, cancellationToken);
            }
        }

        context.User = WithPermissions(user, effective);
        await next(context);
    }

    /// <summary>
    /// Enters a person into an organization in a scope (a request, or work a request does in another organization):
    /// decides why they may act there and works out their permissions there.
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <param name="chosen">The organization.</param>
    /// <param name="userId">The person.</param>
    /// <param name="token">The permissions of their access token (every organization).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their permissions there.</returns>
    internal static async Task<HashSet<string>> EnterAsync(IServiceProvider services, Organization chosen, Guid userId, IReadOnlySet<string> token, CancellationToken cancellationToken)
    {
        var memberships = services.GetRequiredService<Memberships>();
        var platform = OrganizationPermissions.IsPlatformAdministrator(token);

        // A platform administrator holds every permission everywhere; where they also work they are a member (their
        // work there is the organization's own), elsewhere they use the platform's powers (audited twice).
        var access = (await memberships.GetMembershipsAsync(userId, cancellationToken)).Contains(chosen.Id)
            ? OrganizationAccess.Member
            : platform ? OrganizationAccess.Platform : OrganizationAccess.Guest;
        services.GetRequiredService<OrganizationContext>().Enter(chosen, access);

        IReadOnlySet<string> here = access == OrganizationAccess.Member && !platform
            ? await services.GetRequiredService<AccessCache>().GetAsync(
                $"permissions:{userId}:{chosen.Id}",
                async () => (IReadOnlySet<string>)(await services.GetRequiredService<IPermissionResolver>().GetEffectivePermissionsAsync(userId, cancellationToken)).ToHashSet(StringComparer.Ordinal))
            : new HashSet<string>();

        // A guest takes part only where a member let them in (a signer, a chat member); someone who merely lost their
        // positions there keeps none of a participant's powers.
        var participant = access != OrganizationAccess.Guest || (await memberships.GetAdmissionsAsync(userId, cancellationToken)).Contains(chosen.Id);
        return OrganizationPermissions.Effective(platform ? OrganizationAccess.Platform : access, token, here, participant);
    }

    /// <summary>
    /// Replaces the permission claims of the signed-in identity (the other claims and their issuer stay, so the
    /// antiforgery token, bound to the subject and its issuer, keeps working).
    /// </summary>
    /// <param name="user">The principal.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The new principal.</returns>
    internal static ClaimsPrincipal WithPermissions(ClaimsPrincipal user, IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Identity is not ClaimsIdentity identity)
        {
            return user;
        }

        var issuer = identity.FindFirst(AppClaimTypes.Subject)?.Issuer ?? ClaimsIdentity.DefaultIssuer;
        var replaced = identity.Clone();
        foreach (var claim in replaced.FindAll(AppClaimTypes.Permission).ToList())
        {
            replaced.RemoveClaim(claim);
        }

        replaced.AddClaims(permissions.Order(StringComparer.Ordinal).Select(p => new Claim(AppClaimTypes.Permission, p, ClaimValueTypes.String, issuer, issuer)));
        return new ClaimsPrincipal([replaced, .. user.Identities.Where(i => !ReferenceEquals(i, identity))]);
    }

    /// <summary>
    /// Takes from the token's permissions the platform-wide ones the person no longer holds anywhere. Few people hold any,
    /// so an ordinary request reads nothing.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="userId">The person.</param>
    /// <param name="token">The permissions of the access token; the lost ones are removed.</param>
    /// <param name="cache">The access cache.</param>
    /// <returns>A task.</returns>
    private static async Task DropLostPlatformWideAsync(HttpContext context, Guid userId, HashSet<string> token, AccessCache cache)
    {
        if (!token.Overlaps(OrganizationPermissions.PlatformWide))
        {
            return;
        }

        var permissions = context.RequestServices.GetRequiredService<IAccountPermissions>();
        var method = context.Request.Method;
        var reads = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
        IReadOnlySet<string> held;
        try
        {
            held = reads
                ? await cache.GetAsync($"platform-wide:{userId}", async () => (IReadOnlySet<string>)(await permissions.GetCompleteUnionAsync(userId, context.RequestAborted)).ToHashSet(StringComparer.Ordinal))
                : (await permissions.GetCompleteUnionAsync(userId, context.RequestAborted)).ToHashSet(StringComparer.Ordinal);
        }
        catch (OrganizationUnavailableException)
        {
            // One of their organizations does not answer. A read keeps what the token says, for the minutes it lives; a
            // change is made only with what the others confirm, as the next token will say (the renewal reads the same).
            if (reads)
            {
                return;
            }

            held = (await permissions.GetUnionAsync(userId, context.RequestAborted)).ToHashSet(StringComparer.Ordinal);
        }

        token.RemoveWhere(p => OrganizationPermissions.PlatformWide.Contains(p) && !held.Contains(p));
    }

    /// <summary>
    /// Answers that the organization is unavailable for now (its database is not up to date).
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task.</returns>
    private static Task UnavailableAsync(HttpContext context)
        => Results.Problem(Texts.T("Організація тимчасово недоступна: її базу даних оновлюють."), statusCode: StatusCodes.Status503ServiceUnavailable, extensions: new Dictionary<string, object?> { ["code"] = "organization_unavailable", [RetryAfter.Member] = TimeSpan.FromSeconds(30) })
            .ExecuteAsync(context);
}
