using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Integrations.ApiKeys.Queries.ListAllApiKeys;

/// <summary>
/// Reads the keys an administrator sees.
/// </summary>
/// <param name="administration">Which keys these are.</param>
/// <param name="lists">Reads the lists.</param>
internal sealed class ListAllApiKeysHandler(ApiKeyAdministration administration, ApiKeyLists lists) : IRequestHandler<ListAllApiKeysQuery, IReadOnlyList<ApiKeyDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ApiKeyDto>> HandleAsync(ListAllApiKeysQuery request, CancellationToken cancellationToken)
        => await lists.ReadAsync(await administration.FindAsync(cancellationToken), cancellationToken);
}
