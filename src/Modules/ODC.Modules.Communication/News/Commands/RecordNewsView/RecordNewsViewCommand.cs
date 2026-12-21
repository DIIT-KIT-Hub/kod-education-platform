using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// The current user opened a published article.
/// </summary>
/// <param name="Id">The article.</param>
[NoPermission("The news are the cabinet's own: every signed-in person reads the published ones.")]
public sealed record RecordNewsViewCommand(Guid Id) : ICommand<Result<NewsViewCountDto>>;
