using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.LiftLegalHold;

/// <summary>
/// Lifts a legal hold.
/// </summary>
/// <param name="Id">The hold.</param>
[RequirePermission(Permissions.Documents.Destroy)]
[RequiresStepUp]
public sealed record LiftLegalHoldCommand(Guid Id) : ICommand<Result>;
