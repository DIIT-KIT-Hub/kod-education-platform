namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A verified archive time-stamp of a long-term copy.
/// </summary>
/// <param name="At">The time it certifies.</param>
/// <param name="AuthorityValidTo">The end of its authority's certificate, by which it is to be renewed; <see langword="null"/> of the
/// national algorithms, whose library does not name it.</param>
internal sealed record CadesCopyStamp(DateTimeOffset At, DateTimeOffset? AuthorityValidTo);
