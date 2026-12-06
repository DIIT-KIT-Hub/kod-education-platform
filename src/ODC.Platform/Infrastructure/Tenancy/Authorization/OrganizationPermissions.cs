using System.Collections.Frozen;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.SharedKernel.Access;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Which permissions a person has in the organization of a request. The access token carries the union of the
/// permissions of every organization the person works in; in one organization they hold:
/// <list type="bullet">
/// <item>a platform administrator (<c>administration.all</c>): all of them, everywhere;</item>
/// <item>a member: those of their positions there, plus the platform-wide ones they hold anywhere;</item>
/// <item>a guest the organization let in (a participation: a signer, a chat member): the platform-wide ones and what a
/// participant needs (to see and sign a document, to write in a chat they are in);</item>
/// <item>any other signed-in person (someone who left it, or opens a news of the whole cabinet): the platform-wide ones
/// and reading the news of the whole cabinet only.</item>
/// </list>
/// </summary>
public static class OrganizationPermissions
{
    /// <summary>
    /// Gets the permissions that are not bound to an organization: the roles catalog and the support desk (requests to
    /// the platform live in the master database). The audit log is an organization's (<c>audit.view</c> reads the trail
    /// of the organization where it is held); only a platform administrator reads every trail. These permissions are
    /// handed out only by a holder of <c>roles.manage</c> (<c>UserDirectory.CanAssign</c>).
    /// </summary>
    public static FrozenSet<string> PlatformWide { get; } = FrozenSet.Create(
        StringComparer.Ordinal,
        Permissions.Administration.AllOrganizations,
        Permissions.Roles.Manage,
        Permissions.Tickets.Manage);

    /// <summary>
    /// Gets what a participant from another organization may do there (the data rules limit it to their documents and
    /// chats).
    /// </summary>
    public static FrozenSet<string> Participant { get; } = FrozenSet.Create(
        StringComparer.Ordinal,
        Permissions.Documents.View,
        Permissions.Documents.Sign,
        Permissions.Chats.Use,
        Permissions.News.View);

    /// <summary>
    /// Gets what a signed-in person who neither works in an organization nor takes part in it may do there: read its news
    /// of the whole cabinet (the news slices show a guest nothing else).
    /// </summary>
    public static FrozenSet<string> Visitor { get; } = FrozenSet.Create(StringComparer.Ordinal, Permissions.News.View);

    /// <summary>
    /// Whether the token makes its owner a platform administrator.
    /// </summary>
    /// <param name="token">The permissions of the access token.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsPlatformAdministrator(IReadOnlySet<string> token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return token.Contains(Permissions.Administration.AllOrganizations);
    }

    /// <summary>
    /// The permissions in one organization.
    /// </summary>
    /// <param name="access">Why the person may act there.</param>
    /// <param name="token">The permissions of the access token (every organization).</param>
    /// <param name="here">The permissions of the person's positions there (members only).</param>
    /// <param name="participant">Whether a guest takes part there (a participation); a guest without one only visits.</param>
    /// <returns>The permissions.</returns>
    public static HashSet<string> Effective(OrganizationAccess access, IReadOnlySet<string> token, IReadOnlySet<string> here, bool participant = true)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(here);
        var platform = token.Where(PlatformWide.Contains);
        return access switch
        {
            OrganizationAccess.Platform => [.. token],
            OrganizationAccess.Member => [.. here, .. platform],
            OrganizationAccess.Guest when participant => [.. token.Where(Participant.Contains), .. platform],
            OrganizationAccess.Guest => [.. token.Where(Visitor.Contains), .. platform],
            _ => [.. platform],
        };
    }
}
