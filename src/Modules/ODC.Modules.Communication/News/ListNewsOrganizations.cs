using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Services;
using ODC.Modules.People.Contracts;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Models;

namespace ODC.Modules.Communication.News;

/// <summary>
/// The organizations the current user publishes news for (sent to the structure feature as a unit options query).
/// </summary>
public static class ListNewsOrganizations
{
    /// <summary>
    /// <c>GET /api/v1/news/organizations</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => NewsService.MapNews(api).MapGet("organizations", HandleAsync).RequirePermission(Permissions.News.Manage);

        /// <summary>
        /// Gets the organizations the user publishes news for; <c>cabinetWide</c> tells whether news for the whole cabinet
        /// (no organization) are allowed too.
        /// </summary>
        /// <param name="unitOptions">Lists the units of a permission scope.</param>
        /// <param name="principal">The signed-in user.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The organizations.</returns>
        private static async Task<Ok<NewsOrganizationsResponseDto>> HandleAsync(
            IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> unitOptions,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken)
        {
            var options = await unitOptions.HandleAsync(new ListUnitOptionsQuery(Permissions.News.Manage), cancellationToken);
            return TypedResults.Ok(new NewsOrganizationsResponseDto([.. options.Where(static unit => unit.IsOrganization)], principal.HasPermission(Permissions.Administration.AllOrganizations)));
        }
    }
}
