using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// The current user opened a published article.
/// </summary>
/// <param name="Id">The article.</param>
[RequirePermission(Permissions.News.View)]
public sealed record RecordNewsViewCommand(Guid Id) : ICommand<Result<NewsViewCountDto>>;
