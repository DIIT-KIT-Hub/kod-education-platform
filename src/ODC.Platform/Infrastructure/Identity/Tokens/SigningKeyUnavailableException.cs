namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Thrown when the signing key made no signature for a token: the hardware that holds it
/// (<see cref="JwtOptions.HardwareKey"/>) is busy, unreachable or refused. Nothing is wrong with the request or the sign-in,
/// so the answer is 503 <c>signing_unavailable</c> and the browser keeps what it has.
/// </summary>
public sealed class SigningKeyUnavailableException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SigningKeyUnavailableException"/> class.
    /// </summary>
    public SigningKeyUnavailableException()
        : base("The signing key of the tokens made no signature.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SigningKeyUnavailableException"/> class with a message.
    /// </summary>
    /// <param name="message">The message.</param>
    public SigningKeyUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SigningKeyUnavailableException"/> class with a message and the cause.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">What the key or its hardware answered.</param>
    public SigningKeyUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
