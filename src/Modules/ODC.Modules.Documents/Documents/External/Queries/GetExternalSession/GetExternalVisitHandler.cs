using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// Handles <see cref="GetExternalVisitQuery"/>.
/// </summary>
/// <param name="desk">Checks the invitation.</param>
/// <param name="organization">The organization that invited.</param>
/// <param name="accessor">The request.</param>
internal sealed class GetExternalVisitHandler(ExternalDesk desk, OrganizationContext organization, IHttpContextAccessor accessor) : IRequestHandler<GetExternalVisitQuery, Result<ExternalVisitDto>>
{
    /// <inheritdoc />
    public async Task<Result<ExternalVisitDto>> HandleAsync(GetExternalVisitQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var stage = ExternalSessions.Of(accessor.HttpContext)?.ProvenAs is null ? ExternalStage.Identification : ExternalStage.Document;
        var signer = found.Value.Signer;
        return new ExternalVisitDto(stage, organization.Require().Name, signer.TaxNumber is not null, signer.Edrpou is not null, signer.IsEuropean);
    }
}
