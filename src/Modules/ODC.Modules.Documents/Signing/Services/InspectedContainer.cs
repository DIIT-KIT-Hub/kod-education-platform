using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a file signed outside the cabinet holds.
/// </summary>
/// <param name="Format">The format, read from the file.</param>
/// <param name="Files">The files it signs, in their order.</param>
/// <param name="Signatures">Its signatures, in their order.</param>
internal sealed record InspectedContainer(SignatureFormat Format, IReadOnlyList<InspectedFile> Files, IReadOnlyList<ImportedSignatureFindings> Signatures);
