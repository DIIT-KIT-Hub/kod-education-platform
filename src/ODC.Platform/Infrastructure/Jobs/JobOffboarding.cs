using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Ends the jobs of a person who left the organization: what they ordered as a member is neither finished nor given to them.
/// Somebody who holds a position there again by then keeps theirs; the rights they were made with are compared anyway.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class JobOffboarding(OrganizationDbContext db) : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var person = domainEvent.UserId;
        if (!await db.StaffPositions.AsNoTracking().AnyAsync(p => p.UserId == person, cancellationToken))
        {
            await JobHygiene.CloseOfAsync(db, [person], cancellationToken);
        }
    }
}
