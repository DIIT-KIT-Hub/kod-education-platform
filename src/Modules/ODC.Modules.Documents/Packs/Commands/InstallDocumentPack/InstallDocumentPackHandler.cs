using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Persistence;
using ODC.Modules.Documents.Packs.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// Creates everything in one save, so a pack is never installed by half.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="planner">The plans of the packs.</param>
/// <param name="addressing">The steps addressed to positions.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class InstallDocumentPackHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentPackPlanner planner,
    RouteAddressing addressing,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<InstallDocumentPackCommand, Result<DocumentPackInstallationDto>>
{
    /// <summary>
    /// The error code of an installation another change of the types or routes got ahead of.
    /// </summary>
    public const string ChangedErrorCode = "document_pack_changed";

    /// <inheritdoc />
    public async Task<Result<DocumentPackInstallationDto>> HandleAsync(InstallDocumentPackCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (DocumentPacks.Find(request.Id, planner.Today) is not { } pack)
        {
            return DocumentPackPlanner.NotFound();
        }

        var codes = request.Codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (codes.Any(code => !pack.Types.Any(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase))))
        {
            return Error.Validation(Texts.T("Оберіть види документів із переліку набору."));
        }

        if (codes.Count == 0 && !request.IncludeRoute)
        {
            return Error.Validation(Texts.T("Оберіть, що саме додати з набору."));
        }

        return await DomainErrors.RunGuardedAsync<DocumentPackInstallationDto>(() => ModelRules.InTransactionAsync(db, ct => InstallAsync(pack, codes, request.IncludeRoute, me, ct), cancellationToken));
    }

    /// <summary>
    /// Creates what may be created of the choice and records it, in the transaction that holds the limits of the types and of
    /// the base routes.
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="codes">The chosen types.</param>
    /// <param name="includeRoute">Whether the route was chosen.</param>
    /// <param name="me">Who installs it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done, or the refusal.</returns>
    private async Task<Result<DocumentPackInstallationDto>> InstallAsync(DocumentPack pack, HashSet<string> codes, bool includeRoute, Guid me, CancellationToken cancellationToken)
    {
        // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
        db.DiscardChanges();
        audit.Discard();
        await CountLimits.LockAsync(db, DocumentTypeService.LimitLock, null, cancellationToken);
        if (includeRoute)
        {
            await CountLimits.LockAsync(db, SavedRouteService.LimitLock, null, cancellationToken);
        }

        var plan = await planner.PlanAsync(pack, cancellationToken);
        var chosen = plan.Types.Where(t => codes.Contains(t.Definition.Code)).ToList();
        var toCreate = chosen.FindAll(static t => t.CanCreate);
        var skipped = chosen.FindAll(static t => !t.CanCreate).ConvertAll(static t => DocumentPackTexts.Display(t.Definition.Name));
        if (plan.ExistingTypes + toCreate.Count > DocumentType.MaxTypes)
        {
            return Error.Validation(
                Texts.T("В організації вже {0} видів документів, а разом із набором стало б {1}. Можна мати не більше {2}: оберіть менше видів або видаліть непотрібні.", plan.ExistingTypes, plan.ExistingTypes + toCreate.Count, DocumentType.MaxTypes),
                "document_type_limit");
        }

        SavedRoute? route = null;
        if (includeRoute && plan.Route.CanCreate)
        {
            var stages = await addressing.DescribeAsync(plan.Route.Stages, cancellationToken);
            if (!stages.IsSuccess)
            {
                return stages.Error;
            }

            route = new SavedRoute(me, plan.Route.Definition.Name, isShared: true);
            route.SetStages(stages.Value);
            route.SetSignature(null, null, null);
            db.SavedRoutes.Add(route);
        }

        // The route the pack created before serves the types that are added now.
        var routeId = route?.Id ?? plan.Route.ExistingId;
        var types = toCreate.ConvertAll(t => (t.Definition.Code, Type: t.Definition.Create(t.SortOrder, t.Definition.TakesRoute ? routeId : null)));
        if (types.Count > 0 || route is not null)
        {
            db.DocumentTypes.AddRange(types.Select(static t => t.Type));
            var installation = new InstalledDocumentPack(pack, types.ConvertAll(static t => new InstalledPackType(t.Code, t.Type.Id)), route?.Id, me, timeProvider.GetUtcNow());
            db.InstalledDocumentPacks.Add(installation);
            audit.Add(
                AuditActions.DocumentPackInstalled,
                nameof(InstalledDocumentPack),
                installation.Id.ToString(),
                $"«{pack.Name}» ({pack.Id}, {pack.Version}): {string.Join(", ", types.Select(static t => t.Type.Code))}");
            if (await SaveAsync(cancellationToken) is { } refused)
            {
                return refused;
            }
        }

        return new DocumentPackInstallationDto(
            types.ConvertAll(static t => new CreatedPackTypeDto(t.Type.Id, DocumentPackTexts.Display(t.Type.Name))),
            route is null ? null : DocumentPackTexts.Display(route.Name),
            skipped);
    }

    /// <summary>
    /// Saves the installation; a code, a name or a route another request took or deleted meanwhile refuses all of it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentTypeConfiguration.CodeIndex)
            || DatabaseErrors.IsUniqueViolation(exception, DocumentTypeConfiguration.NameIndex)
            || DatabaseErrors.IsUniqueViolation(exception, SavedRouteConfiguration.SharedNameIndex)
            || DatabaseErrors.IsForeignKeyViolation(exception))
        {
            return Error.Conflict(Texts.T("Види документів або маршрути щойно змінилися. Відкрийте набір ще раз і перевірте перелік."), ChangedErrorCode);
        }
    }
}
