using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.DeleteSignerGroup;

/// <summary>
/// Deletes the group. One that a route begins to name at the same moment is found gone when the route is saved or reached.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="groups">The shared rules of the groups.</param>
internal sealed class DeleteSignerGroupHandler(OrganizationDbContext db, SignerGroupService groups) : IRequestHandler<DeleteSignerGroupCommand, Result>
{
    /// <summary>
    /// The error code of a group a route names.
    /// </summary>
    public const string InUseCode = "signer_group_in_use";

    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteSignerGroupCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var group = await db.SignerGroups.Include(static g => g.Members).FirstOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (group is null)
        {
            return SignerGroupService.NotFound();
        }

        if (await db.DocumentRouteAddresses.AnyAsync(a => a.SourceId == id && a.ResolvedAt == null, cancellationToken)
            || await db.SavedRouteSigners.AnyAsync(s => s.SourceId == id, cancellationToken))
        {
            return Error.Conflict(Texts.T("Група є в маршрутах документів або в збережених маршрутах. Спершу приберіть її звідти."), InUseCode);
        }

        db.SignerGroups.Remove(group);
        return await groups.SaveAsync(group, AuditActions.SignerGroupDeleted, cancellationToken);
    }
}
