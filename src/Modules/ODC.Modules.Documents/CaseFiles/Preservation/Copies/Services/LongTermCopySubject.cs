using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// A certificate of a file that must stay verifiable: a signer's or the authority's of a time-stamp.
/// </summary>
/// <param name="Certificate">The certificate.</param>
/// <param name="Extra">The certificates carried beside it.</param>
/// <param name="At">The moment it was used.</param>
/// <param name="IsCovered">Whether the file already holds revocation data about it.</param>
/// <param name="IsStampAuthority">Whether it made a time-stamp.</param>
internal sealed record LongTermCopySubject(X509Certificate2 Certificate, X509Certificate2Collection Extra, DateTimeOffset At, bool IsCovered, bool IsStampAuthority);
