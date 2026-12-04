using ODC.Web.Security;
using ODC.Web.Shared.Domain.Tenancy;
using ODC.Web.Shared.Identity;

namespace ODC.Web.Infrastructure.Tenancy;

/// <summary>
/// Runs work in the database of an organization: a scope of its own with the organization chosen, so every service (the
/// organization's database, catalogs, positions) works as in a request of that organization. Inside a request (a list
/// gathered from the person's organizations) the person acts there with their own access and permissions there, never
/// with those of the request's organization; the server's own work (seeding, background services) acts as the system.
/// </summary>
/// <param name="scopes">Creates the scopes.</param>
public sealed class OrganizationScopes(IServiceScopeFactory scopes)
{
    /// <summary>
    /// Runs work in an organization.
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
        if (request?.Items[OrganizationMiddleware.TokenPermissionsItem] is IReadOnlySet<string> token
            && request.User.UserId is { } userId
            && services.GetRequiredService<ICurrentUser>() is CurrentUser current)
        {
            var permissions = await OrganizationMiddleware.EnterAsync(services, organization, userId, token, request.RequestAborted);
            current.Use(OrganizationMiddleware.WithPermissions(request.User, permissions));
        }
        else
        {
            services.GetRequiredService<OrganizationContext>().Enter(organization, OrganizationAccess.System);
        }

        return await work(services);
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
}
