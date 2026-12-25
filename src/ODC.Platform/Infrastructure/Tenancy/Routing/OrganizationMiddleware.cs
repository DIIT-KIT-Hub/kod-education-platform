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
/// first, never taken from the token because a database does not answer, and a member's permissions in the organization
/// are the database's too: a changing request reads both, a read uses what was read within a minute, so a power taken
/// away is gone before the token is. A changing request takes nothing else from the token or the cache either (review
/// R2-C04): the membership and the admission are read now, and a guest or a platform administrator keeps only what the
/// databases still confirm. An unknown or suspended organization answers 404 — to someone who is signed in;
/// anybody else gets the answer of an existing one. A request of an API key works in the key's organization alone (another
/// address answers 404 too), as the member its owner is there, with the key's scopes of the owner's permissions
/// (<see cref="ApiKeyDefaults.Narrow"/>). A provisioning connection (<see cref="ScimDefaults"/>) works in its organization alone
/// too, as the system: it has no permission, and only the addresses of SCIM know it.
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
        if (user.ExternalInvitationId is not null)
        {
            await EnterInvitedAsync(context, registry, organization, schema);
            await next(context);
            return;
        }

        if (user.ScimConnectionId is not null)
        {
            if (await EnterConnectionAsync(context, registry, organization, schema))
            {
                await next(context);
            }

            return;
        }

        if (context.Items[OrganizationPathMiddleware.CodeItem] is string code)
        {
            chosen = await registry.FindByCodeAsync(code, cancellationToken);
            if (user.ApiKeyId is not null && chosen?.Id != ApiKeyDefaults.OrganizationOf(user))
            {
                await NotFoundAsync(context);
                return;
            }

            if (user.UserId is null && (chosen is not { IsActive: true } || !schema.IsCurrent(chosen)))
            {
                // Nobody signed in learns which codes exist (audit TEN-09): the request goes on as at the address of an
                // organization that does, so the API asks for a sign-in and the sign-in itself works.
                await next(context);
                return;
            }

            if (chosen is not { IsActive: true })
            {
                await NotFoundAsync(context);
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
        var changes = Changes(context.Request);
        var mine = changes ? await memberships.ReadMembershipsAsync(userId, cancellationToken) : await memberships.GetMembershipsAsync(userId, cancellationToken);
        if (changes)
        {
            await KeepConfirmedAsync(context, userId, token, mine, memberships);
        }
        else
        {
            await DropLostPlatformWideAsync(context, userId, token, cache);
        }

        if (chosen is null && ApiKeyDefaults.OrganizationOf(user) is { } own)
        {
            // The handler of the key checked a moment ago that the organization works.
            chosen = await registry.FindAsync(own, cancellationToken);
            if (chosen is not { IsActive: true } || !schema.IsCurrent(chosen))
            {
                await UnavailableAsync(context);
                return;
            }
        }

        var platform = OrganizationPermissions.IsPlatformAdministrator(token);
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
            effective = await EnterAsync(context.RequestServices, chosen, userId, token, changes, cancellationToken);
            ApiKeyDefaults.Narrow(user, chosen.Id, effective);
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
    /// <param name="token">The permissions of their access token (every organization), for a change only what the databases
    /// confirm.</param>
    /// <param name="fresh">Whether the membership, a member's permissions and a guest's admission are read from the database
    /// now (<see cref="Changes"/>), not taken from the cache of a minute, which another server's change does not reach
    /// (reviews PIPE-06, R2-C04).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their permissions there.</returns>
    internal static async Task<HashSet<string>> EnterAsync(IServiceProvider services, Organization chosen, Guid userId, IReadOnlySet<string> token, bool fresh, CancellationToken cancellationToken)
    {
        var memberships = services.GetRequiredService<Memberships>();
        var platform = OrganizationPermissions.IsPlatformAdministrator(token);

        // A platform administrator holds every permission everywhere; where they also work they are a member (their
        // work there is the organization's own), elsewhere they use the platform's powers (audited twice).
        var mine = fresh ? await memberships.ReadMembershipsAsync(userId, cancellationToken) : await memberships.GetMembershipsAsync(userId, cancellationToken);
        var access = mine.Contains(chosen.Id)
            ? OrganizationAccess.Member
            : platform ? OrganizationAccess.Platform : OrganizationAccess.Guest;
        services.GetRequiredService<OrganizationContext>().Enter(chosen, access);

        async Task<IReadOnlySet<string>> ReadAsync()
            => (await services.GetRequiredService<IPermissionResolver>().GetEffectivePermissionsAsync(userId, cancellationToken)).ToHashSet(StringComparer.Ordinal);

        IReadOnlySet<string> here = new HashSet<string>();
        if (access == OrganizationAccess.Member && !platform)
        {
            here = fresh
                ? await ReadAsync()
                : await services.GetRequiredService<AccessCache>().GetAsync($"permissions:{userId}:{chosen.Id}", ReadAsync);
        }

        // A guest takes part only where a member let them in (a signer, a chat member); someone who merely lost their
        // positions there keeps none of a participant's powers.
        var participant = access != OrganizationAccess.Guest;
        if (!participant)
        {
            var admissions = fresh ? await memberships.ReadAdmissionsAsync(userId, cancellationToken) : await memberships.GetAdmissionsAsync(userId, cancellationToken);
            participant = admissions.Contains(chosen.Id);
        }

        return OrganizationPermissions.Effective(platform ? OrganizationAccess.Platform : access, token, here, participant);
    }

    /// <summary>
    /// Whether a request may change something (any method but GET, HEAD and OPTIONS): its permissions are read from the
    /// databases, never from the cache.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    internal static bool Changes(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !HttpMethods.IsOptions(request.Method);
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
    /// Leaves of the token's permissions, for a request that changes something, only those the person's organizations
    /// confirm now (review R2-C04): a platform administrator uses every one of them in organizations they do not work in, a
    /// guest what a participant needs. A person with neither — nothing platform-wide, let in nowhere else — uses nothing of
    /// the token (a member's permissions are read where they are used), so their request asks no other organization. One
    /// that does not answer confirms nothing, like for the platform-wide ones (review PIPE-05).
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="userId">The person.</param>
    /// <param name="token">The permissions of the access token; the unconfirmed ones are removed.</param>
    /// <param name="mine">The organizations the person works in.</param>
    /// <param name="memberships">The memberships of people.</param>
    /// <returns>A task.</returns>
    private static async Task KeepConfirmedAsync(HttpContext context, Guid userId, HashSet<string> token, List<Guid> mine, Memberships memberships)
    {
        if (token.Overlaps(OrganizationPermissions.PlatformWide)
            || (token.Overlaps(OrganizationPermissions.Participant) && (await memberships.ReadAdmissionsAsync(userId, context.RequestAborted)).Exists(id => !mine.Contains(id))))
        {
            token.IntersectWith(await ReadHeldAsync(context, userId));
        }
    }

    /// <summary>
    /// Takes from the token's permissions the platform-wide ones the person no longer holds anywhere, for a read. Few
    /// people hold any, so an ordinary request reads nothing. When one of their organizations does not answer, only what the
    /// others confirm is left, for a read and a change alike (review PIPE-05): an administrator whose rights come from that
    /// organization alone is without them until it answers again.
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

        // A read keeps the answer for a minute, a partial one too: an organization that is down is not asked at every one.
        var held = await cache.GetAsync($"platform-wide:{userId}", () => ReadHeldAsync(context, userId));
        token.RemoveWhere(p => OrganizationPermissions.PlatformWide.Contains(p) && !held.Contains(p));
    }

    /// <summary>
    /// Reads what the person holds in any of their organizations. Called before the request's token is known to
    /// <see cref="OrganizationScopes"/>, so the organizations are read as the server.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The permissions: of every organization, or of those that answer.</returns>
    private static async Task<IReadOnlySet<string>> ReadHeldAsync(HttpContext context, Guid userId)
    {
        var permissions = context.RequestServices.GetRequiredService<IAccountPermissions>();
        try
        {
            return (await permissions.GetCompleteUnionAsync(userId, context.RequestAborted)).ToHashSet(StringComparer.Ordinal);
        }
        catch (OrganizationUnavailableException)
        {
            // What the answering organizations confirm, as the next token will say (its renewal reads the same).
            return (await permissions.GetUnionAsync(userId, context.RequestAborted)).ToHashSet(StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Enters the organization of a provisioning connection as the system. The handler of its token already answered an address
    /// of another organization, or one that does not work, in the protocol's own words: whatever still gets here goes no
    /// further.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="registry">The registry of organizations.</param>
    /// <param name="organization">The organization of the request.</param>
    /// <param name="schema">The schema the organizations' databases must have.</param>
    /// <returns><see langword="false"/> when the request was refused.</returns>
    private static async Task<bool> EnterConnectionAsync(HttpContext context, OrganizationRegistry registry, OrganizationContext organization, OrganizationSchema schema)
    {
        var own = ScimDefaults.OrganizationOf(context.User) is { } id ? await registry.FindAsync(id, context.RequestAborted) : null;
        if (own is not { IsActive: true } || (context.Items[OrganizationPathMiddleware.CodeItem] is string code && (await registry.FindByCodeAsync(code, context.RequestAborted))?.Id != own.Id))
        {
            await NotFoundAsync(context);
            return false;
        }

        if (!schema.IsCurrent(own))
        {
            await UnavailableAsync(context);
            return false;
        }

        organization.Enter(own, OrganizationAccess.System);
        return true;
    }

    /// <summary>
    /// Enters the organization that invited a person without an account, whatever address the request came by. When it does
    /// not work, or the address names another one, the invitation opens nothing: the request goes on as nobody's, so a new
    /// code can still be entered.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="registry">The registry of organizations.</param>
    /// <param name="organization">The organization of the unit of work.</param>
    /// <param name="schema">Which organizations work.</param>
    /// <returns>A task.</returns>
    private static async Task EnterInvitedAsync(HttpContext context, OrganizationRegistry registry, OrganizationContext organization, OrganizationSchema schema)
    {
        var invitedBy = ExternalSignerDefaults.OrganizationOf(context.User) is { } id ? await registry.FindAsync(id, context.RequestAborted) : null;
        if (invitedBy is { IsActive: true }
            && schema.IsCurrent(invitedBy)
            && (context.Items[OrganizationPathMiddleware.CodeItem] is not string code || string.Equals(code, invitedBy.Code, StringComparison.OrdinalIgnoreCase)))
        {
            organization.Enter(invitedBy, OrganizationAccess.Anonymous);
            return;
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity());
    }

    /// <summary>
    /// Answers that there is no such organization.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task.</returns>
    private static Task NotFoundAsync(HttpContext context)
        => Results.Problem(Texts.T("Організацію не знайдено."), statusCode: StatusCodes.Status404NotFound, extensions: new Dictionary<string, object?> { ["code"] = "organization_not_found" })
            .ExecuteAsync(context);

    /// <summary>
    /// Answers that the organization is unavailable for now (its database is not up to date).
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task.</returns>
    private static Task UnavailableAsync(HttpContext context)
        => Results.Problem(Texts.T("Організація тимчасово недоступна: її базу даних оновлюють."), statusCode: StatusCodes.Status503ServiceUnavailable, extensions: new Dictionary<string, object?> { ["code"] = "organization_unavailable", [RetryAfter.Member] = TimeSpan.FromSeconds(30) })
            .ExecuteAsync(context);
}
