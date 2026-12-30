using System.Collections.Frozen;
using System.Security.Claims;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Security;

/// <summary>
/// Resolves the current user from the HTTP request.
/// </summary>
/// <param name="httpContextAccessor">The HTTP context accessor.</param>
public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    /// <summary>
    /// The cached permission set.
    /// </summary>
    private FrozenSet<string>? _permissions;

    /// <summary>
    /// The principal the cached permission set was built from (a circuit may receive a refreshed principal).
    /// </summary>
    private ClaimsPrincipal? _permissionsSource;

    /// <summary>
    /// The principal of work done in another organization than the request's (see <see cref="Use"/>).
    /// </summary>
    private ClaimsPrincipal? _scoped;

    /// <summary>
    /// Where the person asked for the work of this scope from, when it is not done in their request (see <see cref="UseClient"/>).
    /// </summary>
    private (string? IpAddress, string? UserAgent)? _client;

    /// <inheritdoc />
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    /// <inheritdoc />
    public Guid? Id => IsAuthenticated ? Principal!.UserId : null;

    /// <inheritdoc />
    public string? DisplayName => IsAuthenticated ? Principal!.FullName : null;

    /// <inheritdoc />
    public string? IpAddress => _client is { } client ? client.IpAddress : httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    /// <inheritdoc />
    /// <remarks>
    /// A request of an API key names the key first (<see cref="ApiKeyDefaults.DescribeClient"/>): the audit trail keeps it
    /// in the column its chain covers.
    /// </remarks>
    public string? UserAgent
    {
        get
        {
            if (_client is { } client)
            {
                return client.UserAgent;
            }

            return httpContextAccessor.HttpContext is { } context
                ? ApiKeyDefaults.DescribeClient(context.User, context.Request.Headers.UserAgent.ToString())
                : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlySet<string> Permissions
    {
        get
        {
            var principal = Principal;
            if (_permissions is null || !ReferenceEquals(principal, _permissionsSource))
            {
                _permissionsSource = principal;
                _permissions = principal?.Identity?.IsAuthenticated == true
                    ? principal.FindAll(AppClaimTypes.Permission).Select(static c => c.Value).ToFrozenSet(StringComparer.Ordinal)
                    : FrozenSet<string>.Empty;
            }

            return _permissions;
        }
    }

    /// <summary>
    /// Gets the principal of the request.
    /// </summary>
    private ClaimsPrincipal? Principal => _scoped ?? httpContextAccessor.HttpContext?.User;

    /// <inheritdoc />
    public bool Has(string permission) => Permissions.Contains(permission);

    /// <summary>
    /// Makes this scope's user the given principal: the request's person with their permissions in the organization of
    /// the scope (work a request does in another organization).
    /// </summary>
    /// <param name="principal">The principal.</param>
    internal void Use(ClaimsPrincipal principal) => _scoped = principal;

    /// <summary>
    /// Names the address and the browser the person asked for the work of this scope from: a worker does it later, and the
    /// audit trail names where it was ordered.
    /// </summary>
    /// <param name="ipAddress">The address.</param>
    /// <param name="userAgent">The browser.</param>
    internal void UseClient(string? ipAddress, string? userAgent) => _client = (ipAddress, userAgent);
}
