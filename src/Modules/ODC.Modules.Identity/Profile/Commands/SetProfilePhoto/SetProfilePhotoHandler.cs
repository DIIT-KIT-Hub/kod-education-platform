using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;

/// <summary>
/// Stores the avatar (AVIF, 320 px square) and removes the previous one after the save.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The signed-in person.</param>
/// <param name="media">The image library.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SetProfilePhotoHandler(MasterDbContext db, ICurrentUser currentUser, MediaLibrary media, IAuditLogger audit) : IRequestHandler<SetProfilePhotoCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(SetProfilePhotoCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The photo belongs to the account (master database only): a person without a position anywhere sets it too,
        // so nothing here may need an organization's database.
        var user = currentUser.Id is { } me ? await db.Users.FirstOrDefaultAsync(u => u.Id == me, cancellationToken) : null;
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var added = await media.AddAsync(request.File, MediaPurpose.Avatar, user.Id, request.Crop, cancellationToken);
        if (!added.IsSuccess)
        {
            return added.Error;
        }

        var previous = user.PhotoId is { } old ? await db.MediaFiles.FirstOrDefaultAsync(m => m.Id == old, cancellationToken) : null;
        user.SetPhoto(added.Value.Id);
        if (previous is not null)
        {
            media.Remove(previous);
        }

        audit.Add(AuditActions.ProfilePhotoChanged, nameof(User), user.Id.ToString(), null);
        await media.SaveChangesAsync(cancellationToken);
        return added.Value.Id;
    }
}
