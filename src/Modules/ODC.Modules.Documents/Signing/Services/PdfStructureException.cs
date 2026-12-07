namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A PDF whose structure the server does not read: broken (no cross-reference that matches its objects, a syntax error,
/// a duplicate key) or beyond the limits of <see cref="PdfLimits"/> (<see cref="TooComplex"/>: nesting, sizes, the
/// deadline). Thrown inside the PDF reading only; <see cref="PdfIncrement"/> turns it into its verdict.
/// </summary>
internal sealed class PdfStructureException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PdfStructureException"/> class.
    /// </summary>
    public PdfStructureException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfStructureException"/> class.
    /// </summary>
    /// <param name="message">What is wrong.</param>
    public PdfStructureException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfStructureException"/> class.
    /// </summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public PdfStructureException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the PDF goes beyond a limit rather than being broken.
    /// </summary>
    public bool TooComplex { get; init; }

    /// <summary>
    /// A broken structure.
    /// </summary>
    /// <param name="message">What is wrong.</param>
    /// <returns>The exception.</returns>
    public static PdfStructureException Malformed(string message) => new(message);

    /// <summary>
    /// A structure beyond a limit.
    /// </summary>
    /// <param name="message">Which limit.</param>
    /// <returns>The exception.</returns>
    public static PdfStructureException Limit(string message) => new(message) { TooComplex = true };
}
