using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

/// <summary>
/// What a registrar chooses from for an incoming document.
/// </summary>
/// <param name="Units">The units whose documents they register, in the order of the tree.</param>
/// <param name="Journals">The active journals of incoming documents.</param>
public sealed record IncomingOptionsDto(IReadOnlyList<UnitOptionDto> Units, IReadOnlyList<IncomingJournalDto> Journals);
