using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Lets one operation at a time reach the hardware that holds the signing key. .NET does not promise that one key object
/// may be used by several threads, the token library shares the object among all requests, and a TPM or a PKCS#11 session
/// does one operation at a time anyway. The lane belongs to the process, since the settings check opens the same key as
/// the server.
/// </summary>
internal static class JwtHardwareLane
{
    /// <summary>
    /// How long an operation waits for its turn: hardware that stopped answering must not collect the server's threads.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The turn. The thread that has it may take it again.
    /// </summary>
    private static readonly Lock Turn = new();

    /// <summary>
    /// Runs an operation when its turn comes.
    /// </summary>
    /// <typeparam name="T">What the operation gives.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>Its result.</returns>
    /// <exception cref="CryptographicException">The turn did not come in time.</exception>
    public static T Run<T>(Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!Turn.TryEnter(LongestWait))
        {
            throw new CryptographicException("The hardware of the JWT signing key is busy or does not answer.");
        }

        try
        {
            return operation();
        }
        finally
        {
            Turn.Exit();
        }
    }
}
