using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// The page where anybody signs a file of their own without an account (<c>Signing:PublicTool</c>). The file, the key and the
/// signature stay in the browser; the server only passes the library's messages to the providers, in a lane and within limits
/// of its own, so visitors never take the turns of the people who sign documents here.
/// </summary>
public sealed class PublicSigningOptions
{
    /// <summary>
    /// How many exchanges one client address may hold without a setting of its own.
    /// </summary>
    private const int UsualShare = 4;

    /// <summary>
    /// Gets or sets a value indicating whether the page works. Off, its addresses answer 404 and the page says so.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets how many exchanges with the providers all visitors together may hold at once on one server.
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentRequests { get; set; } = 8;

    /// <summary>
    /// Gets or sets how many of them one client address may hold, never more than <see cref="ConcurrentRequests"/>: one more
    /// visitor of an office behind that address is told that the server is busy. Without a value four, or all of them when there
    /// are fewer: a smaller lane set before this setting existed still starts (review R3-F02).
    /// </summary>
    [Range(1, 64)]
    public int? ConcurrentRequestsPerAddress { get; set; }

    /// <summary>
    /// Gets or sets the messages to the providers in a minute from one client address: reading a key whose provider is not
    /// chosen asks up to thirty servers, a signature sends up to eight messages, and an office may stand behind one address.
    /// </summary>
    [Range(1, 10_000)]
    public int RequestsPerAddress { get; set; } = 120;

    /// <summary>
    /// Gets or sets the messages to the providers in a minute of all visitors of the cabinet together: a provider that is asked
    /// too often may refuse the server's address, and with it everybody who signs documents here.
    /// </summary>
    [Range(1, 100_000)]
    public int RequestsInTotal { get; set; } = 600;

    /// <summary>
    /// How many exchanges one client address may hold.
    /// </summary>
    /// <returns>The number.</returns>
    public int ShareOfAddress() => ConcurrentRequestsPerAddress ?? Math.Min(UsualShare, ConcurrentRequests);
}
