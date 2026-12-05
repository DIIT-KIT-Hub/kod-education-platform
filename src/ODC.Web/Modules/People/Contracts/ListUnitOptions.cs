using ODC.Web.Messaging;
using ODC.Web.Security;
using ODC.Web.Shared.Domain.Access;
using ODC.Web.Shared.Models;

namespace ODC.Web.Modules.People.Contracts;

/// <summary>
/// The active units where an administrative permission of the current user applies, as a flat hierarchical list for
/// select inputs. Other modules send this query with their own permission (news); the structure endpoint asks with
/// <c>structure.manage</c>, the users list with <c>users.view</c>.
/// </summary>
public static class ListUnitOptions
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Permission">The administrative permission, e.g. <c>users.manage</c>.</param>
    [RequirePermission(Permissions.Structure.Manage, Permissions.Users.View, Permissions.Users.Manage, Permissions.News.Manage)]
    public sealed record Query(string Permission) : IQuery<IReadOnlyList<UnitOption>>;
}
