namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A long-term copy of a file with XAdES signatures, with what it is checked against.
/// </summary>
/// <param name="Original">The stored file the copy was made of: the signature file, or the copy before this one.</param>
/// <param name="Copy">The copy.</param>
/// <param name="Files">The signed files with their names (the name of the only one may be unknown).</param>
/// <param name="Priority">Whose turn comes first at the verifier of the national algorithms.</param>
internal sealed record XadesCopyEvidence(
    byte[] Original,
    byte[] Copy,
    IReadOnlyList<(string? Name, byte[] Data)> Files,
    NationalSignaturePriority Priority = NationalSignaturePriority.Low);
