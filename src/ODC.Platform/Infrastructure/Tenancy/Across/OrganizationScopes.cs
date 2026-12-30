using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the server's own scopes choose the organization of their unit of work

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// Runs work in the database of an organization: a scope of its own with the organization chosen, so every service (the
/// organization's database, catalogs, positions) works as in a request of that organization. Inside a request (a list
/// gathered from the person's organizations) the person acts there with their own access and permissions there, never
/// with those of the request's organization; the server's own work (seeding, background services) acts as the system. What a
/// worker does for a person who ordered it (<see cref="RunAsPersonAsync{T}"/>) acts as that person, wherever it goes on.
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
    /// The person the work under way is done for by a worker, if it is: set by <see cref="RunAsPersonAsync{T}"/>, so the
    /// scopes its work opens in other organizations act as that person too, never as the system.
    /// </summary>
    private static readonly AsyncLocal<IdentifiedPerson?> PersonWork = new();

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
        PersonWork.Value = null;
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        ActAsSystem(services, organization);
        await work(services);
    }

    /// <summary>
    /// Runs in an organization what a person ordered and a worker does for them later: as that person, with the rights they
    /// have at this moment by the databases (never by a token or a cache), in their language, and with the address they
    /// ordered it from in the audit trail. It fails closed: an account that is blocked, erased, awaits its activation or
    /// changed its security stamp since, and a person who neither works in the organization nor administers the platform (a
    /// guest too), are refused, and the work never runs as the system instead. Whatever the work opens in other
    /// organizations acts as the person as well, with their rights there.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="organization">The organization.</param>
    /// <param name="person">The person, taken from a sealed order — never from a row anybody else can write.</param>
    /// <param name="work">The work, given the scope's services.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its result, or the refusal.</returns>
    /// <exception cref="OrganizationUnavailableException">The organization, or another one the person's rights depend on, does not answer: try again later.</exception>
    public async Task<Result<T>> RunAsPersonAsync<T>(Organization organization, PersonalWork person, Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(work);
        if (!schema.IsReady(organization))
        {
            throw new OrganizationUnavailableException($"The organization {organization.Code} is not ready.");
        }

        // The account is read by the server: outside this method nothing of it is set (an async method restores its caller's flow).
        ServerWork.Value = true;
        PersonWork.Value = null;
        var identified = await IdentifyAsync(person, cancellationToken);
        var culture = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.Normalize(person.Language) ?? Languages.Ukrainian));
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        if (identified is null)
        {
            return RefusedPerson();
        }

        ServerWork.Value = false;
        PersonWork.Value = identified;
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await ActAsPersonAsync(services, organization, identified, cancellationToken);
        if (services.GetRequiredService<OrganizationContext>().Access is not (OrganizationAccess.Member or OrganizationAccess.Platform))
        {
            return RefusedPerson();
        }

        return Result<T>.Success(await work(services));
    }

    /// <summary>
    /// Runs work in an organization: as the person of the request (with their access and permissions there) or of the work a
    /// worker does for them (<see cref="RunAsPersonAsync{T}"/>), or as the system for the server's own work — outside a
    /// request, or inside <see cref="RunAsServerAsync"/> even when a request started it.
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
        else if (PersonWork.Value is { } person)
        {
            await ActAsPersonAsync(services, organization, person, CancellationToken.None);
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
    /// The refusal of a person who may not have work done for them.
    /// </summary>
    /// <returns>The refusal; it does not say which of the reasons it was.</returns>
    private static Error RefusedPerson()
        => new("job_person", Texts.T("Доступ до організації або вхід до облікового запису змінився після замовлення. Увійдіть ще раз і замовте знову."), ErrorType.Forbidden);

    /// <summary>
    /// Makes a scope the person's: the organization entered with their access and permissions of this moment.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="person">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ActAsPersonAsync(IServiceProvider services, Organization organization, IdentifiedPerson person, CancellationToken cancellationToken)
    {
        if (services.GetRequiredService<ICurrentUser>() is not CurrentUser current)
        {
            throw new InvalidOperationException("The scope cannot act as a person: its current user is another implementation.");
        }

        // Nobody until the rights are read: a failure in between leaves a scope that may do nothing.
        current.Use(new ClaimsPrincipal(new ClaimsIdentity()));
        var permissions = await OrganizationMiddleware.EnterAsync(services, organization, person.Work.UserId, person.Held, fresh: true, cancellationToken);
        current.Use(OrganizationMiddleware.WithPermissions(person.Principal, permissions));
        current.UseClient(person.Work.IpAddress, person.Work.UserAgent);
        if (person.Work.SteppedUp)
        {
            services.GetRequiredService<WorkConfirmation>().Confirm();
        }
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

    /// <summary>
    /// Reads who the person is and what they hold anywhere, as a token would say.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person, or <see langword="null"/> when the account may not work or is not as it was.</returns>
    private async Task<IdentifiedPerson?> IdentifyAsync(PersonalWork person, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        ActAsSystem(services, null);
        var user = await services.GetRequiredService<MasterDbContext>().Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == person.UserId, cancellationToken);
        if (user is not { IsActive: true, AwaitsActivation: false, IsAnonymized: false }
            || (person.Stamp is { } stamp && !string.Equals(stamp, JwtTokenService.StampFingerprint(user.SecurityStamp), StringComparison.Ordinal)))
        {
            return null;
        }

        // Every organization has to answer: rights read from a part of them would be other rights.
        var held = await services.GetRequiredService<IAccountPermissions>().GetCompleteUnionAsync(user.Id, cancellationToken);
        var issuer = services.GetRequiredService<IOptions<JwtOptions>>().Value.Issuer;
        Claim ClaimOf(string type, string value) => new(type, value, ClaimValueTypes.String, issuer, issuer);
        List<Claim> claims =
        [
            ClaimOf(AppClaimTypes.Subject, user.Id.ToString()),
            ClaimOf(AppClaimTypes.FullName, user.FullName),
            ClaimOf(AppClaimTypes.ShortName, user.ShortName),
            ClaimOf(AppClaimTypes.Language, Languages.Normalize(person.Language) ?? Languages.Ukrainian),
        ];
        return new IdentifiedPerson(person, new ClaimsPrincipal(new ClaimsIdentity(claims, "odc.work", AppClaimTypes.FullName, roleType: null)), held);
    }

    /// <summary>
    /// The person a worker does something for.
    /// </summary>
    /// <param name="Work">What they ordered it with.</param>
    /// <param name="Principal">Who they are, without permissions: each scope adds those of its organization.</param>
    /// <param name="Held">The permissions they hold in any organization, as a token would carry them.</param>
    private sealed record IdentifiedPerson(PersonalWork Work, ClaimsPrincipal Principal, IReadOnlySet<string> Held);
}
