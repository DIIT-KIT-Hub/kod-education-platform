namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Reads the public text records of a domain.
/// </summary>
public interface IDomainRecords
{
    /// <summary>
    /// The TXT records of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The texts, none for a name that has none.</returns>
    /// <exception cref="IOException">No name server answered, so nothing is known.</exception>
    Task<IReadOnlyList<string>> ReadTextAsync(string name, CancellationToken cancellationToken);
}
