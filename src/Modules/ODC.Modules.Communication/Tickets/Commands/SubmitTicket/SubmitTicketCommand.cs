using ODC.Modules.Communication.Tickets.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Commands.SubmitTicket;

/// <summary>
/// The request.
/// </summary>
/// <param name="Category">The kind of request.</param>
/// <param name="Priority">The urgency.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Description">The description (plain text).</param>
/// <param name="Files">The attached files.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record SubmitTicketCommand(TicketCategory Category, TicketPriority Priority, string Subject, string Description, IReadOnlyList<FileUpload> Files)
    : ICommand<Result<Guid>>;
