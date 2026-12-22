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

namespace ODC.Modules.Organizations.Organizations.Commands.CancelOrganizationDeletion;

/// <summary>
/// Takes back the deletion of an organization that is not carried out yet: it is suspended again.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="lifecycle">The life of organizations.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
internal sealed class CancelOrganizationDeletionHandler(OrganizationRegistry registry, OrganizationProvisioning lifecycle, IAuditLogger audit) : IRequestHandler<CancelOrganizationDeletionCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CancelOrganizationDeletionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await registry.FindAsync(request.Id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        // Written with the first save of the change (or dropped when it fails before one).
        audit.Add(AuditActions.OrganizationDeletionCancelled, nameof(Organization), organization.Id.ToString(), $"Скасовано видалення організації {OrganizationRules.Describe(organization)}: вона знову призупинена");
        var result = await DomainErrors.RunGuardedAsync(() => lifecycle.CancelDeletionAsync(request.Id, cancellationToken));
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}
