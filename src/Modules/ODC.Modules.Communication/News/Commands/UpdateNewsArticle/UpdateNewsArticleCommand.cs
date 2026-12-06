using ODC.Modules.Communication.News.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Commands.UpdateNewsArticle;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The article.</param>
/// <param name="Article">The new data.</param>
[RequirePermission(Permissions.News.Manage)]
public sealed record UpdateNewsArticleCommand(Guid Id, SaveNewsCommand Article) : ICommand<Result>;
