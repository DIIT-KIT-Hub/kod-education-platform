using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// What the cabinet looked for in a document. It only advises: nothing here judges the document or stops it.
/// </summary>
/// <param name="State">What became of the reading of the file.</param>
/// <param name="Requisites">The requisites of its type; none for a type without a list.</param>
/// <param name="Contracts">The contracts it is linked to.</param>
/// <param name="Duplicates">The documents it may repeat.</param>
public sealed record DocumentChecksDto(
    CaptureState State,
    IReadOnlyList<RequisiteCheckDto> Requisites,
    IReadOnlyList<ContractCheckDto> Contracts,
    IReadOnlyList<PossibleDuplicateDto> Duplicates);
