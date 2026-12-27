using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/appeals/searches</c>.
/// </summary>
/// <param name="View">The tab; those in work when it is left out.</param>
/// <param name="Kind">Only of this kind.</param>
/// <param name="State">Only in this state.</param>
/// <param name="TopicId">Only with this topic.</param>
/// <param name="UnitId">Only those this unit, or one under it, answers.</param>
/// <param name="ExecutorId">Only those this person carries out.</param>
/// <param name="IsMine">Only those the user carries out, themselves or today for an absent colleague.</param>
/// <param name="RegisteredFrom">Only registered on this Kyiv day or later.</param>
/// <param name="RegisteredTo">Only registered on this Kyiv day or earlier.</param>
/// <param name="Search">A part of the index, of the subject or, for a manager, of the applicant's name.</param>
/// <param name="Page">The page, from one.</param>
/// <param name="PageSize">How many rows a page has.</param>
/// <param name="SortBy">The column the rows are sorted by (<c>subject</c>, <c>applicant</c>, <c>state</c>, <c>due</c>, <c>executor</c>); the order of the tab when it is left out or unknown.</param>
/// <param name="Descending">Whether the greatest comes first; only with <paramref name="SortBy"/>.</param>
public sealed record AppealSearchRequestDto(
    AppealListView? View = null,
    AppealKind? Kind = null,
    AppealState? State = null,
    Guid? TopicId = null,
    Guid? UnitId = null,
    Guid? ExecutorId = null,
    bool? IsMine = null,
    DateOnly? RegisteredFrom = null,
    DateOnly? RegisteredTo = null,
    [Display(Name = "Пошук")][MaxLength(200)] string? Search = null,
    int? Page = null,
    int? PageSize = null,
    [Display(Name = "Сортування")][MaxLength(50)] string? SortBy = null,
    bool? Descending = null);
