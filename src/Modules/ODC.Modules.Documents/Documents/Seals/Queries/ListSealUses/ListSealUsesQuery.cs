using ODC.Modules.Documents.Documents.Seals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUses;

/// <summary>
/// Lists the uses of the organization's electronic seal, the newest first.
/// </summary>
[RequirePermission(Permissions.Documents.Seal, Permissions.Audit.View)]
public sealed record ListSealUsesQuery : PageRequest, IQuery<PagedResult<SealUseDto>>
{
    /// <summary>
    /// Gets the first Kyiv day of the uses.
    /// </summary>
    public DateOnly? From { get; init; }

    /// <summary>
    /// Gets the last Kyiv day of the uses (inclusive).
    /// </summary>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Gets the person who put the seal.
    /// </summary>
    public Guid? UserId { get; init; }
}
