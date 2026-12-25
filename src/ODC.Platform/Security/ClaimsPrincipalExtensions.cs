using System.Security.Claims;
using ODC.Platform.Infrastructure.Identity.SignIn;

namespace ODC.Platform.Security;

/// <summary>
/// Helpers for reading cabinet claims from a <see cref="ClaimsPrincipal"/>.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    /// <param name="principal">The principal.</param>
    extension(ClaimsPrincipal principal)
    {
        /// <summary>
        /// Gets the user identifier, or <see langword="null"/> for anonymous users.
        /// </summary>
        public Guid? UserId => Guid.TryParse(principal.FindFirstValue(AppClaimTypes.Subject), out var id) ? id : null;

        /// <summary>
        /// Gets the sign-in the request was authenticated with (its refresh token family), or <see langword="null"/> without
        /// one.
        /// </summary>
        public Guid? SignInId => Guid.TryParse(principal.FindFirstValue(AppClaimTypes.SessionId), out var id) ? id : null;

        /// <summary>
        /// Gets the API key the request was authenticated with, or <see langword="null"/> for a person signed in with a
        /// browser. Only the identity of the key's own scheme counts, whatever claims another one carries.
        /// </summary>
        public Guid? ApiKeyId
        {
            get
            {
                if (principal.Identity?.AuthenticationType != ApiKeyDefaults.AuthenticationScheme)
                {
                    return null;
                }

                return Guid.TryParse(principal.FindFirstValue(ApiKeyDefaults.KeyClaim), out var id) ? id : null;
            }
        }

        /// <summary>
        /// Gets the invitation of a person who signs without an account, or <see langword="null"/> for anybody else. Only the
        /// identity of that scheme counts, whatever claims another one carries.
        /// </summary>
        public Guid? ExternalInvitationId
        {
            get
            {
                if (principal.Identity?.AuthenticationType != ExternalSignerDefaults.AuthenticationScheme)
                {
                    return null;
                }

                return Guid.TryParse(principal.FindFirstValue(ExternalSignerDefaults.InvitationClaim), out var id) ? id : null;
            }
        }

        /// <summary>
        /// Gets the provisioning connection (SCIM) the request was authenticated with, or <see langword="null"/> for anybody
        /// else. Only the identity of that scheme counts, whatever claims another one carries.
        /// </summary>
        public Guid? ScimConnectionId
        {
            get
            {
                if (principal.Identity?.AuthenticationType != ScimDefaults.AuthenticationScheme)
                {
                    return null;
                }

                return Guid.TryParse(principal.FindFirstValue(ScimDefaults.ConnectionClaim), out var id) ? id : null;
            }
        }

        /// <summary>
        /// Gets the full name of the user.
        /// </summary>
        public string FullName => principal.FindFirstValue(AppClaimTypes.FullName) ?? principal.Identity?.Name ?? string.Empty;

        /// <summary>
        /// Gets the short name (with initials) of the user.
        /// </summary>
        public string ShortName => principal.FindFirstValue(AppClaimTypes.ShortName) ?? principal.FullName;

        /// <summary>
        /// Gets the profile photo, or <see langword="null"/> until the user uploads one.
        /// </summary>
        public Guid? PhotoId => Guid.TryParseExact(principal.FindFirstValue(AppClaimTypes.Photo), "N", out var id) ? id : null;

        /// <summary>
        /// Determines whether the user has the permission.
        /// </summary>
        /// <param name="permission">The permission code.</param>
        /// <returns><see langword="true"/> when granted.</returns>
        public bool HasPermission(string permission) => principal.HasClaim(AppClaimTypes.Permission, permission);

        /// <summary>
        /// Determines whether the user has at least one of the permissions.
        /// </summary>
        /// <param name="permissions">The permission codes.</param>
        /// <returns><see langword="true"/> when any is granted.</returns>
        public bool HasAnyPermission(params ReadOnlySpan<string> permissions)
        {
            foreach (var permission in permissions)
            {
                if (principal.HasPermission(permission))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
