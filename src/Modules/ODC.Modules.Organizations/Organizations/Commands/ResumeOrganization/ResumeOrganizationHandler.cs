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

namespace ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;

/// <summary>
/// Resumes the organization.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="lifecycle">The life of organizations.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
internal sealed class ResumeOrganizationHandler(OrganizationRegistry registry, OrganizationProvisioning lifecycle, IAuditLogger audit) : IRequestHandler<ResumeOrganizationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ResumeOrganizationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await registry.FindAsync(request.Id, cancellationToken) is not { } organization)
        {
            return Error.NotFound(Texts.T("Організацію не знайдено."));
        }

        // Written with the first save of the change (or dropped when it fails before one).
        audit.Add(AuditActions.OrganizationResumed, nameof(Organization), organization.Id.ToString(), $"Відновлено організацію {OrganizationRules.Describe(organization)}");
        var result = await DomainErrors.RunGuardedAsync(() => lifecycle.ResumeAsync(request.Id, cancellationToken));
        return result.IsSuccess ? Result.Success() : result.Error;
    }
}
