namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Work a module has for a person that none of their permissions tells of (Documents: the citizens' appeals given to them).
/// The start context of the client names it, so the menu leads there. An implementation is scoped and answers for the
/// current user in the organization of its scope, with one cheap read: it is asked whenever a page of the cabinet starts.
/// </summary>
public interface IPersonalDuties
{
    /// <summary>
    /// Gets the code the client knows the work by.
    /// </summary>
    string Code { get; }

    /// <summary>
    /// Whether the current user has such work now.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    Task<bool> HasAnyAsync(CancellationToken cancellationToken);
}
