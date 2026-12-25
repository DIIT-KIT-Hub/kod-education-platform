using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;

/// <summary>
/// Forbids to destroy a case.
/// </summary>
/// <param name="Id">The case.</param>
/// <param name="Reason">The reason.</param>
[RequirePermission(Permissions.Documents.Destroy)]
public sealed record PlaceCaseFileHoldCommand(Guid Id, string Reason) : ICommand<Result>;
