using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts.Queries;

/// <summary>
/// Paging and filter parameters of the news list.
/// </summary>
[NoPermission("The news are the cabinet's own: every signed-in person reads them; the handler shows drafts only to news.manage.")]
public sealed record ListNewsQuery : PageRequest, IQuery<Result<PagedResult<NewsListItemDto>>>
{
    /// <summary>
    /// Gets the category filter: the code of a category (<see cref="NewsCategoryDto.Code"/>).
    /// </summary>
    [Display(Name = "Категорія")]
    [MaxLength(32)]
    public string? Category { get; init; }

    /// <summary>
    /// Gets a value indicating whether drafts are included (for <c>news.manage</c> only).
    /// </summary>
    public bool? IncludeDrafts { get; init; }
}
