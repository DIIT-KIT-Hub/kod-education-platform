using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes;

/// <summary>
/// Lists the unit type catalog (organization, department, division, sector, branch and custom kinds) with its usage.
/// </summary>
public static class ListUnitTypes
{
    /// <summary>
    /// The request.
    /// </summary>
    [RequirePermission(Permissions.Structure.Manage)]
    public sealed record Query : IQuery<Result<IReadOnlyList<UnitTypeItem>>>;

    /// <summary>
    /// Reads the types; seeded names are shown in the user's language.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="across">Reads every organization (the units of the type).</param>
    internal sealed class Handler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<Query, Result<IReadOnlyList<UnitTypeItem>>>
    {
        /// <inheritdoc />
        public async Task<Result<IReadOnlyList<UnitTypeItem>>> HandleAsync(Query request, CancellationToken cancellationToken)
        {
            var types = await UnitTypeCatalog.ItemsAsync(db, across, null, cancellationToken);
            return Result<IReadOnlyList<UnitTypeItem>>.Success([.. types.Select(static t => t with { Name = StoredText.Display(t.Name), Description = StoredText.Display(t.Description) })]);
        }
    }

    /// <summary>
    /// <c>GET /api/v1/unit-types</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapGet(string.Empty, HandleAsync);

        /// <summary>
        /// Lists the unit types with their usage.
        /// </summary>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The types in display order.</returns>
        private static async Task<Results<Ok<IReadOnlyList<UnitTypeItem>>, ProblemHttpResult>> HandleAsync(
            IRequestHandler<Query, Result<IReadOnlyList<UnitTypeItem>>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Query(), cancellationToken)).ToOk();
    }
}
