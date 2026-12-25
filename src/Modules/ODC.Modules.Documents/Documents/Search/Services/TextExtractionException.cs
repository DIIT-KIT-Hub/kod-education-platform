namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A file whose text cannot be read, with the reason that is stored.
/// </summary>
internal sealed class TextExtractionException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TextExtractionException"/> class.
    /// </summary>
    public TextExtractionException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TextExtractionException"/> class.
    /// </summary>
    /// <param name="message">What was met.</param>
    public TextExtractionException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TextExtractionException"/> class.
    /// </summary>
    /// <param name="message">What was met.</param>
    /// <param name="innerException">The failure.</param>
    public TextExtractionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Gets the reason (<see cref="TextFailureCodes"/>).
    /// </summary>
    public string Code { get; init; } = TextFailureCodes.Damaged;
}
