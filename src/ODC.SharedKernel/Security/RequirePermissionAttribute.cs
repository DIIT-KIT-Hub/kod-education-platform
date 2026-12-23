using Microsoft.AspNetCore.Authorization;

namespace ODC.SharedKernel.Security;

/// <summary>
/// Restricts a request, an endpoint or a hub to users that have at least one of the permissions.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    /// <summary>
    /// The prefix of the policy names (the platform's policy provider builds the policy from the rest).
    /// </summary>
    public const string PolicyPrefix = "perm:";

    /// <summary>
    /// Initializes a new instance of the <see cref="RequirePermissionAttribute"/> class.
    /// </summary>
    /// <param name="permissions">The accepted permission codes.</param>
    public RequirePermissionAttribute(params string[] permissions)
        : base(PolicyPrefix + string.Join('|', permissions)) => Permissions = permissions;

    /// <summary>
    /// Gets the accepted permission codes.
    /// </summary>
    public IReadOnlyList<string> Permissions { get; }
}
