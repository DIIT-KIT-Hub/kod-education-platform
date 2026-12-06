using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;

/// <summary>
/// The request.
/// </summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="AttachmentId">The file.</param>
/// <param name="Thumbnail">Whether the thumbnail of a photo is wanted.</param>
[NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
public sealed record DownloadTicketAttachmentQuery(Guid TicketId, Guid AttachmentId, bool Thumbnail) : IQuery<Result<DownloadableFile>>;
