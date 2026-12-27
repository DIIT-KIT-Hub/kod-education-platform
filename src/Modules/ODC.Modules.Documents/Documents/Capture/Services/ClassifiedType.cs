using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A type a file is taken for.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Level">How much speaks for it.</param>
/// <param name="Signs">The signs found.</param>
internal sealed record ClassifiedType(Guid Id, CaptureLevel Level, IReadOnlyList<string> Signs);
