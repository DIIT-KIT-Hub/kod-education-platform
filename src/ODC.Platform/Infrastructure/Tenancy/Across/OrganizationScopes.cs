using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the server's own scopes choose the organization of their unit of work

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// Runs work in the database of an organization: a scope of its own with the organization chosen, so every service (the
/// organization's database, catalogs, positions) works as in a request of that organization. Inside a request (a list
/// gathered from the person's organizations) the person acts there with their own access and permissions there, never
/// with those of the request's organization; the server's own work (seeding, background services) acts as the system.
/// Work that walks several organizations uses <see cref="TryRunAsync{T}"/>: one organization whose database is down or
/// behind never stops the others.
/// </summary>
/// <param name="scopes">Creates the scopes.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="logger">The logger.</param>
public sealed partial class OrganizationScopes(IServiceScopeFactory scopes, OrganizationSchema schema, ILogger<OrganizationScopes> logger)
{
    /// <summary>
    /// Whether the work under way (this asynchronous flow and what it starts) is the server's own: set by
    /// <see cref="RunAsServerAsync"/>, so the scopes its work opens in other organizations act as the system too, never
    /// as the person of the request it was started from (review R4-Q05).
    /// </summary>
    private static readonly AsyncLocal<bool> ServerWork = new();

    /// <summary>
    /// Runs the server's own work in a scope of its own as the system, even inside a request (the reactions to the
    /// request's events: their unit of work and their audit are theirs, not the person's): the organization entered
    /// with <see cref="OrganizationAccess.System"/>, or none for the master database's work. Every scope the work opens
    /// in turn (<see cref="RunAsync{T}"/>, the work across organizations) acts as the system as well.
    /// </summary>
    /// <param name="scopes">Creates the scope.</param>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database's work.</param>
    /// <param name="work">The work, given the scope's services.</param>
    /// <returns>A task.</returns>
    public static async Task RunAsServerAsync(IServiceScopeFactory scopes, Organization? organization, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(work);

        // An async method restores its caller's flow when it returns: only this work and what it starts are marked.
        ServerWork.Value = true;
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        ActAsSystem(services, organization);
        await work(services);
    }

    /// <summary>
    /// Runs work in an organization: as the person of the request (with their access and permissions there), or as the
    /// system for the server's own work — outside a request, or inside <see cref="RunAsServerAsync"/> even when a
    /// request started it.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="organization">The organization.</param>
    /// <param name="work">The work, given the scope's services.</param>
    /// <returns>Its result.</returns>
    public async Task<T> RunAsync<T>(Organization organization, Func<IServiceProvider, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(work);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var request = services.GetService<IHttpContextAccessor>()?.HttpContext;
        if (ServerWork.Value)
        {
            ActAsSystem(services, organization);
        }
        else if (request?.Items[OrganizationMiddleware.TokenPermissionsItem] is IReadOnlySet<string> token
            && request.User.UserId is { } userId
            && services.GetRequiredService<ICurrentUser>() is CurrentUser current)
        {
            // Not the request's RequestAborted: this also runs the reactions delivered after the request succeeded (a
            // notification, a member's copy), which a client that went away must not cancel halfway (review M10). The
            // work itself takes the token its caller gives it.
            var permissions = await OrganizationMiddleware.EnterAsync(services, organization, userId, token, OrganizationMiddleware.Changes(request.Request), CancellationToken.None);
            ApiKeyDefaults.Narrow(request.User, organization.Id, permissions);
            current.Use(OrganizationMiddleware.WithPermissions(request.User, permissions));
        }
        else
        {
            services.GetRequiredService<OrganizationContext>().Enter(organization, OrganizationAccess.System);
        }

        return await work(services);
    }

    /// <summary>
    /// Runs work in an organization when it is ready (<see cref="OrganizationSchema.IsReady"/>); a failure is logged and
    /// leaves that organization out instead of failing the caller. Cancellation of the caller still throws.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="organization">The organization.</param>
    /// <param name="work">The work, given the scope's services.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns>Whether the work ran, and its result.</returns>
    public async Task<(bool Done, T? Value)> TryRunAsync<T>(Organization organization, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!schema.IsReady(organization))
        {
            return (false, default);
        }

        try
        {
            return (true, await RunAsync(organization, work));
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogLeftOut(logger, organization.Code, exception);
            return (false, default);
        }
    }

    /// <summary>
    /// Runs work in an organization.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="work">The work, given the scope's services.</param>
    /// <returns>A task.</returns>
    public Task RunAsync(Organization organization, Func<IServiceProvider, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return RunAsync<bool>(organization, async services =>
        {
            await work(services);
            return true;
        });
    }

    /// <summary>
    /// Makes a scope the server's own: nobody signed in, whatever request the work was started from, and the
    /// organization (if any) entered with <see cref="OrganizationAccess.System"/>.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="organization">The organization, or <see langword="null"/> for the master database's work.</param>
    private static void ActAsSystem(IServiceProvider services, Organization? organization)
    {
        if (services.GetService<ICurrentUser>() is CurrentUser current)
        {
            current.Use(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()));
        }

        if (organization is not null)
        {
            services.GetRequiredService<OrganizationContext>().Enter(organization, OrganizationAccess.System);
        }
    }

    /// <summary>
    /// Logs an organization left out of work across organizations.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Organization {Code} was left out of work across organizations")]
    private static partial void LogLeftOut(ILogger logger, string code, Exception exception);
}
