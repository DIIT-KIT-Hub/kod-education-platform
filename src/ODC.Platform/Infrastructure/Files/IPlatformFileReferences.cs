namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a module keeps in the master database that names files of the platform, encrypted with the platform's key
/// (Communication: the attachments of requests to the support). Before the platform creates its key, it asks every
/// module: rows that name such files show the key existed, and a new one would leave those files unreadable (review
/// R5-V07, <see cref="FileKeys"/>). When the operator declares the key lost, the module forgets those rows
/// (<see cref="PlatformKeyLoss"/>, review R5-Y01).
/// </summary>
public interface IPlatformFileReferences
{
    /// <summary>
    /// Describes the rows that name files of the platform, if there are any.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A description for the operator (the table), or <see langword="null"/> when there are none.</returns>
    Task<string?> DescribeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Marks for removal, in the master's unit of work, the rows that name files of the platform: the operator declared
    /// the platform's key lost (<c>platform-key lost --yes</c>, review R5-Y01), so those files can never be read again.
    /// The caller saves them with its audit entry and the new key.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many rows go.</returns>
    Task<int> ForgetAsync(CancellationToken cancellationToken);
}
