using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Keeps the OpenAPI document to the media types the API really reads: <see cref="RequestBodies.AnyMediaType"/> is there only
/// so that a request of another type is refused with 415 and a code.
/// </summary>
public sealed class AnyMediaTypeOperationTransformer : IOpenApiOperationTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        operation.RequestBody?.Content?.Remove(RequestBodies.AnyMediaType);
        return Task.CompletedTask;
    }
}
