using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;

/// <summary>
/// Validates and saves the type.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateUnitTypeHandler(MasterDbContext db, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<CreateUnitTypeCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateUnitTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = request.Type;
        if (UnitTypeCatalog.CheckEditor(currentUser) is { } denied)
        {
            return denied;
        }

        if (await UnitTypeCatalog.ValidateAsync(db, null, data, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var isOrganization = data.IsOrganization!.Value;
            var type = new UnitType(data.Code, data.Name, isOrganization);
            type.Update(data.Code, data.Name, data.Description, data.Icon, isOrganization, data.SortOrder);
            db.UnitTypes.Add(type);
            audit.Add(AuditActions.UnitTypeChanged, nameof(UnitType), type.Id.ToString(), $"Створено тип {type.Code} «{type.Name}»");
            await db.SaveChangesAsync(cancellationToken);
            return type.Id;
        });
    }
}
