using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Dtos;

namespace ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;

/// <summary>
/// Body of <c>POST /api/v1/document-exports</c>: the file format with the filters and the sorting of the register.
/// </summary>
/// <param name="Format">The file format.</param>
/// <param name="Scope">The section of the register (every visible document when not given).</param>
/// <param name="Status">The status filter.</param>
/// <param name="TypeId">The type filter.</param>
/// <param name="SignedThisMonth">Whether to take only the documents the user signed this month.</param>
/// <param name="CreatedFrom">The first Kyiv day of registration.</param>
/// <param name="CreatedTo">The last Kyiv day of registration (inclusive).</param>
/// <param name="AuthorId">The author.</param>
/// <param name="UnitId">The unit (with the units under it).</param>
/// <param name="ParticipantId">A person on the route.</param>
/// <param name="Search">A part of the title or the number.</param>
/// <param name="SortBy">The sort key of the register.</param>
/// <param name="Descending">Whether the sorting is descending.</param>
/// <param name="Overdue">Whether to take only the documents whose deadline has passed.</param>
/// <param name="Tags">The tags every document must have.</param>
/// <param name="CounterpartyId">The counterparty every document must name.</param>
/// <param name="ShowAnnexes">Whether annexes have rows of their own.</param>
/// <param name="Content">Whether the search looks into the texts of the files too.</param>
/// <param name="Origin">The origin filter.</param>
/// <param name="WithMyResolutions">Whether to take only the documents with a resolution that waits for the user's report.</param>
/// <param name="CaseFileId">The case every document must lie in.</param>
public sealed record DocumentExportRequestDto(
    [Display(Name = "Формат файлу")][Required] RegisterFormat? Format,
    DocumentScope? Scope = null,
    DocumentStatus? Status = null,
    Guid? TypeId = null,
    bool? SignedThisMonth = null,
    DateOnly? CreatedFrom = null,
    DateOnly? CreatedTo = null,
    Guid? AuthorId = null,
    Guid? UnitId = null,
    Guid? ParticipantId = null,
    [Display(Name = "Пошук")][MaxLength(256)] string? Search = null,
    [Display(Name = "Сортування")][MaxLength(32)] string? SortBy = null,
    bool? Descending = null,
    bool? Overdue = null,
    [Display(Name = "Теги")][MaxLength(DocumentTag.MaxPerDocument)] IReadOnlyList<string>? Tags = null,
    Guid? CounterpartyId = null,
    bool? ShowAnnexes = null,
    bool? Content = null,
    DocumentOrigin? Origin = null,
    bool? WithMyResolutions = null,
    Guid? CaseFileId = null)
{
    /// <summary>
    /// The filters and the sorting as the register takes them.
    /// </summary>
    /// <returns>The request of the register.</returns>
    public ListDocumentsQuery ToFilter() => new()
    {
        Scope = Scope,
        Status = Status,
        TypeId = TypeId,
        Tags = Tags is null ? null : [.. Tags],
        SignedThisMonth = SignedThisMonth,
        CreatedFrom = CreatedFrom,
        CreatedTo = CreatedTo,
        AuthorId = AuthorId,
        UnitId = UnitId,
        ParticipantId = ParticipantId,
        CounterpartyId = CounterpartyId,
        CaseFileId = CaseFileId,
        Search = Search,
        SortBy = SortBy,
        Descending = Descending,
        Overdue = Overdue,
        ShowAnnexes = ShowAnnexes,
        Content = Content,
        Origin = Origin,
        WithMyResolutions = WithMyResolutions,
    };
}
