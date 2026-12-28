namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Thrown when a request is about to change its person's own account — the address, the password, the recovery codes, the
/// profile, the taxpayer number — while the sign-in it was authenticated with no longer stands (review R1-A02): an
/// administrator ended the sessions, reset the password or blocked the account, or the browser signed out, since the
/// request was let in. Nothing is saved; the API answers 401 <c>unauthenticated</c>, as it answers every request of an
/// ended sign-in. The same exception refuses an access token to a sign-in in its last second (review R1-C03).
/// </summary>
/// <remarks>
/// A change of the language or of the photo does not ask (a decision, review R1-B02): neither is security data, and such a
/// request was let in while the sign-in stood, like every change.
/// </remarks>
public sealed class SignInEndedException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignInEndedException"/> class.
    /// </summary>
    public SignInEndedException()
        : base("The sign-in of the request was ended: its change of the account is not saved.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInEndedException"/> class with a message.
    /// </summary>
    /// <param name="message">The message.</param>
    public SignInEndedException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInEndedException"/> class with a message and the cause.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public SignInEndedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
