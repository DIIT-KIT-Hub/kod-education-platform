using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// What was read in a file for its card. The server keeps none of it.
/// </summary>
/// <param name="Source">Where the text comes from.</param>
/// <param name="State">What became of the reading; a file that could not be read is no error.</param>
/// <param name="IsTruncated">Whether the file holds more than was read.</param>
/// <param name="Types">The types, one or those equally likely.</param>
/// <param name="Values">The values, at most three of a field, the strongest first.</param>
public sealed record CaptureDto(
    CaptureSource Source,
    CaptureState State,
    bool IsTruncated,
    IReadOnlyList<TypeSuggestionDto> Types,
    IReadOnlyList<CapturedValueDto> Values);
