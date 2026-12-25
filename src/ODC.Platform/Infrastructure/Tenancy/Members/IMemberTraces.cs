using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What a module keeps in an organization's database about a person and what must not outlive the erasure of the account
/// (Documents: the notes of absences). The platform knows no module's table, so <see cref="AccountAnonymization"/> asks every
/// module, and so does <see cref="ErasedAccounts"/> in a database restored from a backup of before the erasure. An
/// implementation is registered as a singleton: the database, which may be opened as its owner, comes with the call.
/// </summary>
public interface IMemberTraces
{
    /// <summary>
    /// Erases, in the unit of work of an organization's database, what the module keeps about people. The caller saves it
    /// with the erased profiles.
    /// </summary>
    /// <param name="organization">The organization's database.</param>
    /// <param name="members">The people (each a <see cref="Member"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when everything is changed.</returns>
    Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken);
}
