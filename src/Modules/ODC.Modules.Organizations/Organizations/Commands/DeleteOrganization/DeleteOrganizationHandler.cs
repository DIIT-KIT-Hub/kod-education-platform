using ODC.Modules.Organizations.Organizations.Services;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;

/// <summary>
/// Decides the deletion of the organization: after the days of grace, or at once.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="lifecycle">The life of organizations.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
internal sealed class DeleteOrganizationHandler(OrganizationRegistry registry, OrganizationProvisioning lifecycle, IAuditLogger audit) : IRequestHandler<DeleteOrganizationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteOrganizationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await registry.FindAsync(request.Id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        if (!string.Equals(request.Confirmation?.Trim(), organization.Code, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation(Texts.T("Введіть код організації, щоб підтвердити видалення."));
        }

        // Written with the first save of the change (or dropped when it fails before one).
        var atOnce = request.AtOnce || lifecycle.DeletionGraceDays == 0;
        audit.Add(
            atOnce ? AuditActions.OrganizationDeleted : AuditActions.OrganizationDeletionScheduled,
            nameof(Organization),
            organization.Id.ToString(),
            atOnce
                ? $"Видалено організацію {OrganizationRules.Describe(organization)}"
                : $"Призначено видалення організації {OrganizationRules.Describe(organization)}: базу, файли й ключ буде видалено через {lifecycle.DeletionGraceDays} дн.");
        var result = await DomainErrors.RunGuardedAsync(() => lifecycle.DeleteAsync(request.Id, atOnce, cancellationToken));
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}
