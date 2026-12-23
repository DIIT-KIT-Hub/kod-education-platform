using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;

/// <summary>
/// <c>DELETE /api/v1/organizations/{id}</c>.
/// </summary>
internal sealed class DeleteOrganizationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a suspended organization after the days of grace, or at once.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="confirmation">The organization's code typed again.</param>
    /// <param name="atOnce">Whether to delete it now.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        string? confirmation,
        bool? atOnce,
        IRequestHandler<DeleteOrganizationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteOrganizationCommand(id, confirmation, atOnce == true), cancellationToken)).ToNoContent();
}
