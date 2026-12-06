using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The ticket.</param>
/// <param name="Body">The text.</param>
/// <param name="Files">The attached files.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record CommentOnTicketCommand(Guid Id, string? Body, IReadOnlyList<FileUpload> Files) : ICommand<Result>;
