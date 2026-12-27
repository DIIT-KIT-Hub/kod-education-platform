namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A long-term copy with what it is checked against.
/// </summary>
/// <param name="Original">The stored file the copy was made of: the signature file, or the copy before this one.</param>
/// <param name="Copy">The copy.</param>
/// <param name="Document">The signed document; required when the signature is detached.</param>
/// <param name="Priority">Whose turn comes first at the verifier of the national algorithms.</param>
internal sealed record CadesCopyEvidence(
    ReadOnlyMemory<byte> Original,
    ReadOnlyMemory<byte> Copy,
    ReadOnlyMemory<byte>? Document,
    NationalSignaturePriority Priority = NationalSignaturePriority.Low);
