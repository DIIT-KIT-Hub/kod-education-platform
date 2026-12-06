using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;

/// <summary>
/// The request.
/// </summary>
/// <param name="File">The photo.</param>
/// <param name="Crop">The crop square as fractions of the image; the centre square when missing.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record SetProfilePhotoCommand(FileUpload File, ImageCrop? Crop) : ICommand<Result<Guid>>;
