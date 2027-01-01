using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;

/// <summary>
/// Reads the pasted document, else the one at the address: over TLS from a public address, like everything the cabinet asks a
/// provider.
/// </summary>
/// <param name="client">Calls the provider.</param>
/// <param name="time">The clock.</param>
internal sealed class ReadSamlMetadataHandler(SsoClient client, TimeProvider time) : IRequestHandler<ReadSamlMetadataQuery, Result<SamlMetadataDto>>
{
    /// <inheritdoc />
    public async Task<Result<SamlMetadataDto>> HandleAsync(ReadSamlMetadataQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.IsNullOrWhiteSpace(request.Metadata))
        {
            return SamlMetadata.Read(request.Metadata, time.GetUtcNow());
        }

        if (ProviderAddress.Find(request.Address?.Trim()) is not { } address)
        {
            return Error.Validation(Texts.T("Вставте метадані провайдера або вкажіть їхню адресу, що починається з https:// і доступна з інтернету."), SamlMetadata.UnreadableCode);
        }

        return await client.ReadTextAsync(address, cancellationToken) is { } text
            ? SamlMetadata.Read(text, time.GetUtcNow())
            : Error.Validation(Texts.T("За цією адресою метадані не вдалося отримати. Перевірте адресу або вставте документ."), SignInProviders.UnreachableCode);
    }
}
