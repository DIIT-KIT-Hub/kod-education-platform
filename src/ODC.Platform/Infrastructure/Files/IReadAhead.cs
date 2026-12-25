namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// A stream whose bytes come over the network: a reader that knows which part it reads next has it brought without
/// blocking a thread, then reads it from memory (<see cref="EncryptedFile"/> decrypts whole chunks).
/// </summary>
internal interface IReadAhead
{
    /// <summary>
    /// Brings a part into memory.
    /// </summary>
    /// <param name="position">Where it begins.</param>
    /// <param name="count">Its size (what lies beyond the end is left out).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    ValueTask LoadAsync(long position, int count, CancellationToken cancellationToken);
}
