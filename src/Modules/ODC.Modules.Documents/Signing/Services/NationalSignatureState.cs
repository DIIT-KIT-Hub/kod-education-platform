namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Whether the verifier of the national algorithms works (<see cref="INationalSignatures.DescribeAsync"/>, the readiness
/// check): while it does not, every signature of a national algorithm is refused.
/// </summary>
/// <param name="Ready">Whether it verifies signatures now.</param>
/// <param name="Detail">What it uses, or why it does not work.</param>
internal sealed record NationalSignatureState(bool Ready, string Detail);
