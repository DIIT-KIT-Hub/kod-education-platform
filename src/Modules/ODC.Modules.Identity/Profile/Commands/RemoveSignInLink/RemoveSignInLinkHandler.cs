using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RemoveSignInLink;

/// <summary>
/// Removes the link of the current user with a provider. The sessions go on, and the next sign-in at the provider links the
/// account again while the provider vouches for its address: what ends that for good is the provider's settings.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RemoveSignInLinkHandler(MasterDbContext db, ProfileAccount account, IIdentityService identity, IAuditLogger audit) : IRequestHandler<RemoveSignInLinkCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveSignInLinkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var (id, provider) = (user.Id, request.Provider);
        var saved = await identity.UpdateAsync(user, async () =>
        {
            audit.Discard();
            var links = db.UserLogins.Where(l => l.UserId == id && l.LoginProvider == provider);
            var name = await links.Select(static l => l.ProviderDisplayName ?? l.LoginProvider).FirstOrDefaultAsync(cancellationToken);
            if (name is null)
            {
                return Error.NotFound();
            }

            await links.ExecuteDeleteAsync(cancellationToken);
            audit.Add(AuditActions.SsoUnlinked, nameof(User), id.ToString(), $"Вхід через «{name}»", AuditTrail.Platform);
            return Result.Success();
        });
        if (!saved.IsSuccess)
        {
            audit.Discard();
        }

        return saved;
    }
}
