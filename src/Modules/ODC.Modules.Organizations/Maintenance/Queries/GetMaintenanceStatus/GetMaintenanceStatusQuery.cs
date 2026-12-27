using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;

/// <summary>
/// The state of the cabinet's maintenance.
/// </summary>
/// <param name="Bypass">Whether the bypass of this sign-in is on: its cookie is the endpoint's to read.</param>
[NoPermission("Whether the cabinet works is told to anybody, signed in or not: only what is already announced.")]
public sealed record GetMaintenanceStatusQuery(bool Bypass) : IQuery<Result<MaintenanceStatusDto>>;
