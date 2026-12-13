using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.Tickets.Services;

/// <summary>
/// The attachments of requests to the support name files of the platform, encrypted with its key (review R5-V07): the
/// platform creates no new key while any of them exists.
/// </summary>
/// <param name="master">The master database.</param>
internal sealed class TicketFileReferences(MasterDbContext master) : IPlatformFileReferences
{
    /// <inheritdoc />
    public async Task<string?> DescribeAsync(CancellationToken cancellationToken)
        => await master.Set<TicketAttachment>().AnyAsync(cancellationToken) ? "attachments of requests to the support in the master database (ticket_attachments)" : null;
}
