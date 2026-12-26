namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Thrown when the authentication server gave no answer this process may act on: it is down, slow, or issued a token this
/// process cannot check. Whether the sign-in stands is not known then, so the answer is 503 <c>sign_in_unavailable</c>, nobody
/// is signed out and the browser keeps its cookies.
/// </summary>
public sealed class SignInUnavailableException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignInUnavailableException"/> class.
    /// </summary>
    public SignInUnavailableException()
        : base("The authentication server gave no answer.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInUnavailableException"/> class with a message.
    /// </summary>
    /// <param name="message">The message.</param>
    public SignInUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInUnavailableException"/> class with a message and the cause.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public SignInUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
