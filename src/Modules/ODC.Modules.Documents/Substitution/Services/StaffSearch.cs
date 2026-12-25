using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// Finds people of the organization by a part of the name for the pickers of substitutes, groups and executors. Only who
/// works here is found, never a guest.
/// </summary>
internal static class StaffSearch
{
    /// <summary>
    /// The most people an answer holds.
    /// </summary>
    public const int MaxResults = 10;

    /// <summary>
    /// The fewest letters a search begins with.
    /// </summary>
    private const int MinLength = 2;

    /// <summary>
    /// The most words of a search.
    /// </summary>
    private const int MaxWords = 4;

    /// <summary>
    /// Finds people whose names hold every word.
    /// </summary>
    /// <param name="directory">The positions of people.</param>
    /// <param name="people">Among whom.</param>
    /// <param name="term">The typed text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people with their positions; nobody for a shorter text than two letters.</returns>
    public static async Task<IReadOnlyList<UserLookupItemDto>> FindAsync(PositionDirectory directory, IQueryable<Member> people, string? term, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(people);
        var words = (term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Sum(static w => w.Length) < MinLength)
        {
            return [];
        }

        foreach (var word in words.Take(MaxWords))
        {
            people = people.Where(m => m.LastName.Contains(word) || m.FirstName.Contains(word) || (m.MiddleName != null && m.MiddleName.Contains(word)));
        }

        return await directory.FindAsync(people.OrderBy(static m => m.LastName).ThenBy(static m => m.FirstName).ThenBy(static m => m.Id).Take(MaxResults), cancellationToken);
    }
}
