using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A case as something else names it.
/// </summary>
/// <param name="Id">The case.</param>
/// <param name="Year">The year.</param>
/// <param name="Index">The index.</param>
/// <param name="Title">The title.</param>
/// <param name="State">The state.</param>
public sealed record CaseFileRefDto(Guid Id, int Year, string Index, string Title, CaseFileState State);
