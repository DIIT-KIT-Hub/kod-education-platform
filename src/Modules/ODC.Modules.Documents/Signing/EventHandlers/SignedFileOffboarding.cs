using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Signing.EventHandlers;

/// <summary>
/// Schedules the deletion of the files a person kept with the file signing tool once they left the organization
/// (<see cref="SignedFileRetention"/>): nobody else may open them, so they must not hold the quota forever. A second
/// delivery changes nothing.
/// </summary>
/// <param name="retention">The life of the kept files.</param>
internal sealed class SignedFileOffboarding(SignedFileRetention retention) : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        await retention.ScheduleAsync(domainEvent.UserId, cancellationToken);
    }
}
