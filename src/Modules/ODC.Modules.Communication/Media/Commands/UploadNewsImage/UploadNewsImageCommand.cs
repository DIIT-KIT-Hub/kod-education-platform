using ODC.Modules.Communication.Media.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Media.Commands.UploadNewsImage;

/// <summary>
/// The upload.
/// </summary>
/// <param name="File">The uploaded file.</param>
[RequirePermission(Permissions.News.Manage)]
public sealed record UploadNewsImageCommand(FileUpload File) : ICommand<Result<MediaDto>>;
