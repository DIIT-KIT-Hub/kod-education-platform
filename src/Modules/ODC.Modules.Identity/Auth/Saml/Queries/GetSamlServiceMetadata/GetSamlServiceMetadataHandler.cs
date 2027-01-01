using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Identity.Auth.Saml.Queries.GetSamlServiceMetadata;

/// <summary>
/// Writes the metadata from the settings. They are the same whether a provider is set up or not, so they tell nothing of it.
/// </summary>
/// <param name="emailOptions">The settings that name the public address of the cabinet.</param>
internal sealed class GetSamlServiceMetadataHandler(IOptions<EmailOptions> emailOptions) : IRequestHandler<GetSamlServiceMetadataQuery, string>
{
    /// <inheritdoc />
    public Task<string> HandleAsync(GetSamlServiceMetadataQuery request, CancellationToken cancellationToken)
        => Task.FromResult(SamlMetadata.Write(SamlAddresses.Of(emailOptions.Value.SiteUrl)));
}
