using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;

/// <summary>
/// <c>POST /api/v1/sign-in-providers/saml-metadata</c>.
/// </summary>
internal sealed class ReadSamlMetadataEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("saml-metadata", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Reads the metadata of a SAML 2.0 provider for the form of its settings; nothing is saved.
    /// </summary>
    /// <param name="body">The document or its address.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings, or 400 with what is wrong.</returns>
    private static async Task<Results<Ok<SamlMetadataDto>, ProblemHttpResult>> HandleAsync(
        SamlMetadataRequestDto body,
        IRequestHandler<ReadSamlMetadataQuery, Result<SamlMetadataDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReadSamlMetadataQuery(body.Metadata, body.Address), cancellationToken)).ToOk();
}
