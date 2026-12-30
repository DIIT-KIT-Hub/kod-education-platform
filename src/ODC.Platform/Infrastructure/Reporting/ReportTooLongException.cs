namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A PDF would take more pages than anybody prints. <see cref="ReportWriter"/> turns it into the refusal
/// <see cref="ReportLimits.TooLargeCode"/>.
/// </summary>
public sealed class ReportTooLongException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReportTooLongException"/> class.
    /// </summary>
    public ReportTooLongException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportTooLongException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public ReportTooLongException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportTooLongException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public ReportTooLongException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
