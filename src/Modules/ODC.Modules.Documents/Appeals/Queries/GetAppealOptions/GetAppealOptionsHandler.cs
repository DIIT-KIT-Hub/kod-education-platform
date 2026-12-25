using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealOptions;

/// <summary>
/// Reads the options. Whoever only carries appeals out is offered no unit and no topic to filter by.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="registration">The tree of the units.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
internal sealed class GetAppealOptionsHandler(OrganizationDbContext db, AppealDesk desk, RegistrationDesk registration, IAccessScope accessScope)
    : IRequestHandler<GetAppealOptionsQuery, Result<AppealOptionsDto>>
{
    /// <inheritdoc />
    public async Task<Result<AppealOptionsDto>> HandleAsync(GetAppealOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.GetReaderAsync(cancellationToken) is not { ReadsUnits: true } reader)
        {
            return new AppealOptionsDto(false, false, [], [], [], []);
        }

        var topics = await db.AppealTopics.AsNoTracking()
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new AppealTopicDto(t.Id, t.Name, t.SortOrder, t.IsActive))
            .ToListAsync(cancellationToken);
        var units = await registration.ListUnitsAsync(id => reader.ManagesUnit(id) || reader.Viewed is null || reader.Viewed.Contains(id), cancellationToken);
        if (!reader.ManagesAny)
        {
            return new AppealOptionsDto(false, true, [], [], units, topics);
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Appeals.Manage, cancellationToken);
        return new AppealOptionsDto(
            true,
            true,
            units.FindAll(u => reader.ManagesUnit(u.Id)),
            await registration.ListUnitsAsync(scope.Contains, cancellationToken),
            units,
            topics);
    }
}
