using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.DeleteDocumentTemplate;

/// <summary>
/// <c>DELETE /api/v1/document-templates/{id}</c>.
/// </summary>
internal sealed class DeleteDocumentTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentTemplateRateLimitPolicies.DocumentTemplates);

    /// <summary>
    /// Deletes a template: not one documents were made from (409 <c>document_template_in_use</c>).
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteDocumentTemplateCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteDocumentTemplateCommand(id), cancellationToken)).ToNoContent();
}
