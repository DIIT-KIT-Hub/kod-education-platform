namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a module keeps in the master database that names files of the platform, encrypted with the platform's key
/// (Communication: the attachments of requests to the support). Before the platform creates its key, it asks every
/// module: rows that name such files show the key existed, and a new one would leave those files unreadable (review
/// R5-V07, <see cref="FileKeys"/>).
/// </summary>
public interface IPlatformFileReferences
{
    /// <summary>
    /// Describes the rows that name files of the platform, if there are any.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A description for the operator (the table), or <see langword="null"/> when there are none.</returns>
    Task<string?> DescribeAsync(CancellationToken cancellationToken);
}
