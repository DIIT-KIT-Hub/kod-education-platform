using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Commands.DeleteNewsArticle;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The article.</param>
[RequirePermission(Permissions.News.Manage)]
public sealed record DeleteNewsArticleCommand(Guid Id) : ICommand<Result>;
