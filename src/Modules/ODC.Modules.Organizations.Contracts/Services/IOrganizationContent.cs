using ODC.Modules.Organizations.Contracts.Dtos;

namespace ODC.Modules.Organizations.Contracts.Services;

/// <summary>
/// What a module keeps in an organization's database, counted for the card of the organization on
/// <c>/admin/organizations/{code}</c>. Every module with content implements it; the card asks each inside a scope of
/// that organization.
/// </summary>
public interface IOrganizationContent
{
    /// <summary>
    /// Counts the module's content in the organization of the scope.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts, one per kind (<see cref="ContentKinds"/>).</returns>
    Task<IReadOnlyList<ContentCountDto>> CountAsync(CancellationToken cancellationToken);
}
