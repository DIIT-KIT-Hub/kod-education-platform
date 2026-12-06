using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Queries.DownloadChatAttachment;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="AttachmentId">The attachment.</param>
/// <param name="Thumbnail">The thumbnail.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record DownloadChatAttachmentQuery(Guid ChatId, Guid AttachmentId, bool Thumbnail) : IQuery<Result<DownloadableFile>>;
