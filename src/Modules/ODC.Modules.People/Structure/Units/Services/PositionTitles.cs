using System.Linq.Expressions;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.People.Structure.Units.Services;

/// <summary>
/// The shown titles of positions as something a query can sort by.
/// </summary>
internal static class PositionTitles
{
    /// <summary>
    /// The title a list shows for a position (<see cref="StoredText.PositionTitle"/>): the official one, else the name of
    /// the role in the language of the interface. The roles live in the master database, so their names cannot be joined
    /// in a query of an organization's database: they are written into it.
    /// </summary>
    /// <param name="roles">The roles of the catalog.</param>
    /// <returns>The key selector.</returns>
    public static Expression<Func<StaffPosition, string?>> Shown(IReadOnlyDictionary<Guid, CatalogRole> roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var position = Expression.Parameter(typeof(StaffPosition), "p");
        var roleId = Expression.Property(position, nameof(StaffPosition.RoleId));
        Expression name = Expression.Constant(null, typeof(string));
        foreach (var role in roles.Values.OrderBy(static r => r.Id))
        {
            name = Expression.Condition(Expression.Equal(roleId, Expression.Constant(role.Id)), Expression.Constant(StoredText.Display(role.Name), typeof(string)), name);
        }

        return Expression.Lambda<Func<StaffPosition, string?>>(Expression.Coalesce(Expression.Property(position, nameof(StaffPosition.Title)), name), position);
    }
}
