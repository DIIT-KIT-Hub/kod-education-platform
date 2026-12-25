using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.SignerGroups.Services;

/// <summary>
/// Finds the groups of signers and the positions held in the organization by every word of a text, in the names shown (the role
/// and the unit of a position together). Whoever asks must not be a guest: the caller sees to it.
/// </summary>
internal static class AddresseeSearch
{
    /// <summary>
    /// The most answers of a kind.
    /// </summary>
    public const int MaxOfKind = 10;

    /// <summary>
    /// Splits a text into the words to look for.
    /// </summary>
    /// <param name="term">The typed text.</param>
    /// <returns>The words; none for a text shorter than two letters.</returns>
    public static string[] WordsOf(string? term)
    {
        var words = (term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Sum(static w => w.Length) < 2 ? [] : words;
    }

    /// <summary>
    /// Whether a name holds every word.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="words">The words.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Matches(string name, string[] words)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Array.TrueForAll(words, w => name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Finds the groups and the positions.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="catalog">The shared catalogs (the roles).</param>
    /// <param name="words">The words to look for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups first, then the positions.</returns>
    public static async Task<List<RouteAddresseeDto>> FindAsync(OrganizationDbContext db, Catalog catalog, string[] words, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(words);

        // An organization has at most a hundred groups, and the positions held are pairs, not people: both are matched here.
        var groups = await db.SignerGroups.AsNoTracking().OrderBy(static g => g.Name).Select(static g => new { g.Id, g.Name }).ToListAsync(cancellationToken);
        var held = await db.Members.AsNoTracking()
            .Where(static m => m.IsActive)
            .SelectMany(static m => m.Positions)
            .Where(static p => p.OrganizationUnit!.IsActive)
            .Select(static p => new { p.OrganizationUnitId, p.RoleId, Unit = p.OrganizationUnit!.Name })
            .Distinct()
            .ToListAsync(cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var positions = held
            .Where(p => roles.ContainsKey(p.RoleId))
            .Select(p => new RouteAddresseeDto(RouteSourceKind.Position, p.OrganizationUnitId, p.RoleId, $"{roles[p.RoleId].Name}, {p.Unit}"))
            .Where(p => Matches(p.Name, words))
            .OrderBy(static p => p.Name, StringComparer.CurrentCulture)
            .Take(MaxOfKind);
        return [.. groups.Where(g => Matches(g.Name, words)).Take(MaxOfKind).Select(static g => new RouteAddresseeDto(RouteSourceKind.Group, g.Id, null, g.Name)), .. positions];
    }
}
