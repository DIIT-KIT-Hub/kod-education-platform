namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// Whether the verifier of the national algorithms works, for the operator's environment check
/// (<see cref="INationalSignatures.Describe"/>).
/// </summary>
/// <param name="Ready">Whether it verifies signatures now.</param>
/// <param name="Required">Whether the settings ask for it (then a verifier that is not ready is a failure).</param>
/// <param name="Detail">What it uses, or why it does not work.</param>
public sealed record NationalSignatureState(bool Ready, bool Required, string Detail);
