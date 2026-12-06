using ODC.Modules.Communication.News.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Commands.CreateNewsArticle;

/// <summary>
/// The request.
/// </summary>
/// <param name="Article">The article.</param>
[RequirePermission(Permissions.News.Manage)]
public sealed record CreateNewsArticleCommand(SaveNewsCommand Article) : ICommand<Result<Guid>>;
