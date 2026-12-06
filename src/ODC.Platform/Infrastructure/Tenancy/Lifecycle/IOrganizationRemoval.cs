namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// What a module keeps of an organization outside the organization's database (rows in the master database, files in
/// the platform's storage), removed when the organization is deleted for good. Every implementation runs after the
/// database and the files of the organization are gone and before its registry row goes, so it must bear a second run
/// (a start finishes an interrupted deletion).
/// </summary>
public interface IOrganizationRemoval
{
    /// <summary>
    /// Removes what the module keeps of the organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task RemoveAsync(Guid organizationId, CancellationToken cancellationToken);
}
