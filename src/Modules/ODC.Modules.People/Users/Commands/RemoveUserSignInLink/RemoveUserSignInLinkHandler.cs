using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.RemoveUserSignInLink;

/// <summary>
/// Removes the link of an account with a provider; its sessions and its password stay.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RemoveUserSignInLinkHandler(MasterDbContext db, UserDirectory directory, IAuditLogger audit) : IRequestHandler<RemoveUserSignInLinkCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemoveUserSignInLinkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var (id, email, provider) = (user.Value.Id, user.Value.Email, request.Provider);
        return await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                audit.Discard();
                var links = db.UserLogins.Where(l => l.UserId == id && l.LoginProvider == provider);
                var name = await links.Select(static l => l.ProviderDisplayName ?? l.LoginProvider).FirstOrDefaultAsync(ct);
                if (name is null)
                {
                    return Result.Failure(Error.NotFound());
                }

                await links.ExecuteDeleteAsync(ct);
                audit.Add(AuditActions.SsoUnlinked, nameof(User), id.ToString(), $"Вхід через «{name}», {email}", AuditTrail.Platform);
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}
