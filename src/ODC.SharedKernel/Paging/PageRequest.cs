using Microsoft.AspNetCore.Mvc.ModelBinding;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.SharedKernel.Paging;

/// <summary>
/// Common paging, search and sorting parameters of a data grid, bound from the query string. The bound properties are
/// nullable so every parameter is optional for minimal APIs (<c>[AsParameters]</c> treats a non-nullable value type as
/// required); code reads the normalized <see cref="CurrentPage"/>, <see cref="CurrentPageSize"/> and
/// <see cref="IsDescending"/>.
/// </summary>
public record PageRequest
{
    /// <summary>
    /// The default page size.
    /// </summary>
    public const int DefaultPageSize = 20;

    /// <summary>
    /// The maximum page size accepted from clients.
    /// </summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// The highest page number accepted from clients (a larger one is the last page anyway; this keeps the offset
    /// arithmetic far from an overflow).
    /// </summary>
    public const int MaxPage = 1_000_000;

    /// <summary>
    /// How deep a list merged from several databases may be paged (page × size): each database reads every row up to the
    /// end of the page, so a far page is refused (400 <c>page_too_far</c>) instead of reading thousands of rows from each.
    /// </summary>
    public const int MaxMergedRows = 5_000;

    /// <summary>
    /// How many rows all the databases of a merged list may read together (page × size × databases) for a page after the
    /// first: the merge holds them all in memory, so a hundred organizations do not each read <see cref="MaxMergedRows"/>
    /// (review M21). The first page is always read (at most <see cref="MaxPageSize"/> rows from each).
    /// </summary>
    public const int MaxMergedRowsInAll = 20_000;

    /// <summary>
    /// Gets the 1-based page number.
    /// </summary>
    public int? Page { get; init => field = value is null ? null : Math.Clamp(value.Value, 1, MaxPage); }

    /// <summary>
    /// Gets the page size (clamped to 1..<see cref="MaxPageSize"/>).
    /// </summary>
    public int? PageSize { get; init => field = value is null ? null : Math.Clamp(value.Value, 1, MaxPageSize); }

    /// <summary>
    /// Gets the free-text search term.
    /// </summary>
    public string? Search { get; init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }

    /// <summary>
    /// Gets the sort key (grid-specific, unknown keys fall back to the default order).
    /// </summary>
    public string? SortBy { get; init; }

    /// <summary>
    /// Gets a value indicating whether sorting is descending.
    /// </summary>
    public bool? Descending { get; init; }

    /// <summary>
    /// Gets the 1-based page number (1 when not given).
    /// </summary>
    [BindNever]
    public int CurrentPage => Page ?? 1;

    /// <summary>
    /// Gets the page size (<see cref="DefaultPageSize"/> when not given).
    /// </summary>
    [BindNever]
    public int CurrentPageSize => PageSize ?? DefaultPageSize;

    /// <summary>
    /// Gets a value indicating whether sorting is descending (false when not given).
    /// </summary>
    [BindNever]
    public bool IsDescending => Descending ?? false;

    /// <summary>
    /// The refusal of a page too deep for a list merged from several databases, if this one is: past
    /// <see cref="MaxMergedRows"/> in one database or, after the first page, past <see cref="MaxMergedRowsInAll"/> in all.
    /// </summary>
    /// <param name="sources">How many databases the list is merged from.</param>
    /// <returns>The error, or null when the page may be read.</returns>
    public Error? TooFarForMerge(int sources)
    {
        var rows = (long)CurrentPage * CurrentPageSize;
        if (rows > MaxMergedRows || (CurrentPage > 1 && rows * Math.Max(sources, 1) > MaxMergedRowsInAll))
        {
            return Error.Validation(Texts.T("Список задовгий, щоб відкрити цю сторінку. Звузьте його пошуком або фільтрами."), "page_too_far");
        }

        return null;
    }
}
