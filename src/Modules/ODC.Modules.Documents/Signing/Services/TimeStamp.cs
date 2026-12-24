using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A time-stamp token the server verified: its own signature and what it stamps (<see cref="TimeStampTokens.Verify"/>). Whether its
/// authority may issue time-stamps and the trust list vouches for it is judged apart.
/// </summary>
/// <param name="At">The time it certifies.</param>
/// <param name="Authority">The certificate that signed it.</param>
/// <param name="Extra">The certificates the token carries.</param>
internal sealed record TimeStamp(DateTimeOffset At, X509Certificate2 Authority, X509Certificate2Collection Extra);
