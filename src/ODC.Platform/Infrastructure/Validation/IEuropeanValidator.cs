namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// Has a signed file checked by the trusted lists of the EU, in a process of its own. What comes back is the conclusion of the
/// tool there, never one of the cabinet.
/// </summary>
public interface IEuropeanValidator
{
    /// <summary>
    /// Gets a value indicating whether there is a service to ask.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Has a file checked. Its name is not told.
    /// </summary>
    /// <param name="signed">The signed file, after the cabinet's own checks of an upload.</param>
    /// <param name="original">The document it was signed apart from; empty when there is none.</param>
    /// <param name="timeLimit">How long the whole exchange may take.</param>
    /// <param name="cancellationToken">The cancellation token of the caller: nothing else makes it throw.</param>
    /// <returns>The conclusions with the reports, or why there are none.</returns>
    Task<EuropeanValidationAnswer> ValidateAsync(ReadOnlyMemory<byte> signed, ReadOnlyMemory<byte> original, TimeSpan timeLimit, CancellationToken cancellationToken);
}
