using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// <c>POST /api/v1/appeals/{id}/erasure</c>.
/// </summary>
internal sealed class EraseAppealApplicantEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/erasure", HandleAsync)
            .RequirePermission(Permissions.Appeals.Manage)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Erases the personal data of the applicant (403 <c>step_up_required</c> without a fresh confirmation, 409 <c>legal_hold</c>
    /// while a legal hold covers a document of the appeal).
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealErasureRequestDto body,
        IRequestHandler<EraseAppealApplicantCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EraseAppealApplicantCommand(id, body.Revision!.Value), cancellationToken)).ToNoContent();
}
