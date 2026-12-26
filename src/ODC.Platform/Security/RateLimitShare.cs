using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;

namespace ODC.Platform.Security;

/// <summary>
/// One server's share of a rate limit (review RATE-N1). Every server counts the requests in its own memory, so with several
/// of them a person or an address had the whole limit on each. The settings name the limits of the cabinet, and a server
/// enforces the limit divided by the number of its peers (<see cref="OrganizationOptions.Peers"/>: the
/// servers of the cabinet, or the authentication servers), rounded up: together they let through the limit and at most one
/// request more for each server but one. A person whom the balancer keeps on one server (sticky
/// sessions) has that server's share, not the whole. Only limits over time are shared; the requests under way at once are
/// each server's own, since they protect that server.
/// </summary>
public static class RateLimitShare
{
    /// <summary>
    /// The share of one server.
    /// </summary>
    /// <param name="limit">The limit of the cabinet. One that is not positive stays so, and the check of the settings
    /// refuses it.</param>
    /// <param name="servers">The servers of the cabinet.</param>
    /// <returns>The limit one server enforces: at least 1 of a positive limit, the whole of it with one server.</returns>
    public static int Of(int limit, int servers)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(servers, 1);
        var share = limit / servers;
        return limit % servers > 0 ? share + 1 : share;
    }

    /// <summary>
    /// The share of the server that handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The limit of the cabinet.</param>
    /// <returns>The limit this server enforces.</returns>
    public static int Of(HttpContext context, int limit)
    {
        ArgumentNullException.ThrowIfNull(context);
        var organizations = context.RequestServices.GetRequiredService<IOptions<OrganizationOptions>>().Value;
        return Of(limit, context.RequestServices.GetService<IProcessRole>() is { } role ? organizations.Peers(role) : organizations.Servers);
    }
}
