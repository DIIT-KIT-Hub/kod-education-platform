using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;

/// <summary>
/// Gives the annexes their places. The request names all of them: one added or removed meanwhile refuses it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="annexes">The rules of annexes.</param>
/// <param name="packages">Records the change.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ReorderAnnexesHandler(OrganizationDbContext db, DocumentAnnexes annexes, DocumentPackages packages, TimeProvider timeProvider)
    : IRequestHandler<ReorderAnnexesCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ReorderAnnexesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await annexes.FindToChangeAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var byId = package.Annexes.ToDictionary(static a => a.Id);
        if (request.AnnexIds.Count != byId.Count || request.AnnexIds.Distinct().Count() != byId.Count || !request.AnnexIds.All(byId.ContainsKey))
        {
            return Error.Conflict(Texts.T("Перелік додатків змінився. Оновіть сторінку й спробуйте ще раз."), Error.Concurrency().Code);
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            for (var place = 0; place < request.AnnexIds.Count; place++)
            {
                byId[request.AnnexIds[place]].MoveTo(place + 1);
            }

            package.Main.Touch(timeProvider.GetUtcNow());
            var order = string.Join(", ", request.AnnexIds.Select(id => byId[id].RegistrationNumber));
            packages.Record(AuditActions.DocumentAnnexesReordered, package, package.Main, $"{package.Main.RegistrationNumber}: {order}");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
