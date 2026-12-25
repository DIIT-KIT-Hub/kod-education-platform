using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppeal;

/// <summary>
/// Reads the appeal and tells that it was seen, which marks the notifications about it read.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="card">Describes the appeal.</param>
/// <param name="domainEvents">Tells that it was seen.</param>
internal sealed class GetAppealHandler(AppealDesk desk, AppealCard card, DomainEvents domainEvents) : IRequestHandler<GetAppealQuery, Result<AppealDto>>
{
    /// <inheritdoc />
    public async Task<Result<AppealDto>> HandleAsync(GetAppealQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (var reader, var appeal))
        {
            return AppealDesk.NotFound();
        }

        domainEvents.Raise(new ItemSeen(reader.UserId, appeal.Id));
        return await card.DescribeAsync(reader, appeal, cancellationToken);
    }
}
