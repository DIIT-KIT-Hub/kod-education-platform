using ODC.Modules.Communication.Contracts.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Queries.ListNewsCategories;

/// <summary>
/// The categories of the news in their order: the tabs of the feed and the editor's choice.
/// </summary>
[NoPermission("The news are the cabinet's own: every signed-in person reads them and their categories.")]
public sealed record ListNewsCategoriesQuery : IQuery<Result<IReadOnlyList<NewsCategoryDto>>>;
