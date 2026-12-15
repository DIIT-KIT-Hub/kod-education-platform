namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Thrown when a session is about to be issued for an account that changed since the sign-in was made (review R1-Z01): an
/// administrator reset its password, ended its sessions or blocked it between the last check of the sign-in and the
/// session itself. No session is issued; the sign-in answers 401 <c>no_pending_sign_in</c> like any pending sign-in that is
/// gone.
/// </summary>
public sealed class SignInRefusedException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignInRefusedException"/> class.
    /// </summary>
    public SignInRefusedException()
        : base("The account changed since the sign-in was made: no session is issued.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInRefusedException"/> class with a message.
    /// </summary>
    /// <param name="message">The message.</param>
    public SignInRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInRefusedException"/> class with a message and the cause.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public SignInRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
