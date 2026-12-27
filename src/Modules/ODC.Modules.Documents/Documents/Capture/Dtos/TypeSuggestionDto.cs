using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// A type of documents a file is taken for.
/// </summary>
/// <param name="TypeId">The type.</param>
/// <param name="Name">Its name (of a built-in type translated).</param>
/// <param name="Level">How much speaks for it; two equally likely types are both only possible.</param>
/// <param name="Signs">The signs found in the text.</param>
public sealed record TypeSuggestionDto(
    Guid TypeId,
    string Name,
    CaptureLevel Level,
    IReadOnlyList<string> Signs);
