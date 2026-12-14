using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;

/// <summary>
/// <c>GET /api/v1/signing/tax-number-evidence/{userId}</c> (a platform administrator only).
/// </summary>
internal sealed class ListTaxNumberEvidenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapGet("signing/tax-number-evidence/{userId:guid}", HandleAsync).WithTags("Signing").RequirePermission(Permissions.Administration.AllOrganizations);

    /// <summary>
    /// Lists the evidence of the account's confirmed taxpayer numbers.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The confirmations, newest first; 404 for an unknown account.</returns>
    private static async Task<Results<Ok<IReadOnlyList<TaxNumberEvidenceDto>>, ProblemHttpResult>> HandleAsync(
        Guid userId,
        IRequestHandler<ListTaxNumberEvidenceQuery, Result<IReadOnlyList<TaxNumberEvidenceDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTaxNumberEvidenceQuery(userId), cancellationToken)).ToOk();
}
