namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Whether the signing library given to browsers is the checked release (<see cref="ISigningLibraryIntegrity.Check"/>).
/// </summary>
/// <param name="Intact">Whether every file matches and nothing was added.</param>
/// <param name="Problems">What differs (empty when intact).</param>
internal sealed record SigningLibraryState(bool Intact, IReadOnlyList<string> Problems);
