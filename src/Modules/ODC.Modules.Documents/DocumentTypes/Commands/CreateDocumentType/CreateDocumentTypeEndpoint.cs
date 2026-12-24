using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;

/// <summary>
/// <c>POST /api/v1/document-types</c>.
/// </summary>
internal sealed class CreateDocumentTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentTypes);

    /// <summary>
    /// Adds a type of documents (409 <c>document_type_taken</c>, <c>document_type_template_taken</c>).
    /// </summary>
    /// <param name="body">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        DocumentTypeRequestDto body,
        IRequestHandler<CreateDocumentTypeCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateDocumentTypeCommand(body.Code ?? string.Empty, body.Name, body.ToSettings()), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/document-types/{id}");
}
