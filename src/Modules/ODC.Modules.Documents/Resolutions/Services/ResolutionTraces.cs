using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// What goes with an erased person: what others wrote about their work as they returned a report. The resolutions and the
/// reports are the organization's record of what was done about a document and stay.
/// </summary>
internal sealed class ResolutionTraces : IMemberTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(members);
        var parts = await organization.ResolutionAssignees
            .Where(a => a.ReturnReason != null && members.Contains(a.UserId))
            .ToListAsync(cancellationToken);
        foreach (var part in parts)
        {
            part.ForgetReason();
        }
    }
}
