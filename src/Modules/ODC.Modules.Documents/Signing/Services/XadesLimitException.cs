namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An XML signature goes beyond a limit of <see cref="XadesLimits"/> (size, nodes, nesting, references, objects,
/// certificates, canonicalized bytes or the deadline): it is refused as too complex, never read further.
/// </summary>
internal sealed class XadesLimitException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="XadesLimitException"/> class.
    /// </summary>
    public XadesLimitException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesLimitException"/> class.
    /// </summary>
    /// <param name="message">Which limit.</param>
    public XadesLimitException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesLimitException"/> class.
    /// </summary>
    /// <param name="message">Which limit.</param>
    /// <param name="innerException">The cause.</param>
    public XadesLimitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
