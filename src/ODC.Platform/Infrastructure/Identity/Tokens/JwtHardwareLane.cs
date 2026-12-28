using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Lets one operation at a time reach the hardware that holds the signing key. .NET does not promise that one key object
/// may be used by several threads, the token library shares the object among all requests, and a TPM or a PKCS#11 session
/// does one operation at a time anyway. The lane belongs to the process, since the settings check opens the same key as
/// the server.
/// </summary>
/// <remarks>
/// Hardware that stopped answering must not collect the server's threads (review R1-D07: every request that needed a
/// signature held one for the whole wait). Once a wait ran out the lane counts as stalled: one operation at a time still
/// waits for its turn, to find out whether the device answers again, and every other one is refused at once. The first
/// operation that comes back from the device — the one that held it all along, or the one that waited — opens the lane to
/// everybody again.
/// </remarks>
internal static class JwtHardwareLane
{
    /// <summary>
    /// How long an operation waits for its turn: hardware that stopped answering must not collect the server's threads.
    /// </summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The turn. The thread that has it may take it again.
    /// </summary>
    private static readonly Lock Turn = new();

    /// <summary>
    /// 1 while a wait for the turn ran out and no operation has come back from the device since, else 0.
    /// </summary>
    private static int _stalled;

    /// <summary>
    /// 1 while an operation waits for the turn of a stalled lane, else 0.
    /// </summary>
    private static int _probing;

    /// <summary>
    /// Gets a value indicating whether a wait ran out and the device has not answered since.
    /// </summary>
    internal static bool IsStalled => Volatile.Read(ref _stalled) != 0;

    /// <summary>
    /// Runs an operation when its turn comes.
    /// </summary>
    /// <typeparam name="T">What the operation gives.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>Its result.</returns>
    /// <exception cref="CryptographicException">The turn did not come in time, or the device stopped answering and another
    /// operation is finding out whether it does again.</exception>
    public static T Run<T>(Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        // The thread that has the turn takes it again without a wait, stalled or not.
        var probes = false;
        if (IsStalled && !Turn.IsHeldByCurrentThread)
        {
            if (Interlocked.CompareExchange(ref _probing, 1, 0) != 0)
            {
                throw new CryptographicException("The hardware of the JWT signing key does not answer; one operation at a time finds out whether it does again.");
            }

            probes = true;
        }

        try
        {
            if (!Turn.TryEnter(LongestWait))
            {
                Volatile.Write(ref _stalled, 1);
                throw new CryptographicException("The hardware of the JWT signing key is busy or does not answer.");
            }

            try
            {
                return operation();
            }
            finally
            {
                Turn.Exit();

                // The device came back, with a result or a failure of its own: it answers.
                Volatile.Write(ref _stalled, 0);
            }
        }
        finally
        {
            if (probes)
            {
                Volatile.Write(ref _probing, 0);
            }
        }
    }
}
