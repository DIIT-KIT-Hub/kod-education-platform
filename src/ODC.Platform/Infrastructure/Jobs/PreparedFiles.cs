using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What a module calls when it erased somebody's personal data: a file prepared before may still name them.
/// </summary>
public static class PreparedFiles
{
    /// <summary>
    /// Takes the prepared files and the reports of an organization away, whoever ordered them: they can be made again.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static Task ExpireAllAsync(OrganizationDbContext db, CancellationToken cancellationToken) => JobHygiene.ExpireEverythingAsync(db, cancellationToken);
}
