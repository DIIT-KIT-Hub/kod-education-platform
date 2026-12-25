using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;

/// <summary>
/// Sums up the resolutions under control in the units where a position of the user grants <c>documents.control</c> or <c>documents.manage</c>.
/// </summary>
/// <param name="Days">The period of the executed ones: 30, 90 or 365 days.</param>
[RequirePermission(Permissions.Documents.Control, Permissions.Documents.Manage)]
public sealed record GetControlBoardQuery(int Days) : IQuery<Result<ControlBoardDto>>;
