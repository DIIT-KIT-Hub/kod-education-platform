using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;

/// <summary>
/// One taking of a resolution off control.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Resolution">The resolution as it is now.</param>
/// <param name="By">Who took it off.</param>
/// <param name="RemovedAt">When.</param>
/// <param name="Reason">Why.</param>
public sealed record ControlRemovalDto(Guid Id, ResolutionListItemDto Resolution, UserRefDto By, DateTimeOffset RemovedAt, string Reason);
