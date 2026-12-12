namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Thrown when a request that completes its pending sign-in (<see cref="TwoFactorRedemptions.Require"/>) ends it but does
/// not redeem its token: another request completed the same sign-in first (a hold whose lease ran out meanwhile), or the
/// token expired in between. No session is issued; the sign-in answers 401 <c>no_pending_sign_in</c> like any pending
/// sign-in that is gone (review R1-Q05: it answered 500).
/// </summary>
public sealed class PendingSignInTakenException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PendingSignInTakenException"/> class.
    /// </summary>
    public PendingSignInTakenException()
        : base("The pending sign-in was completed by another request or has expired.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PendingSignInTakenException"/> class with a message.
    /// </summary>
    /// <param name="message">The message.</param>
    public PendingSignInTakenException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PendingSignInTakenException"/> class with a message and the cause.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public PendingSignInTakenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
