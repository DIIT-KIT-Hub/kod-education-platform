using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;

/// <summary>
/// Records that a contract was ended early.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Day">The day it ended.</param>
/// <param name="Reason">Why.</param>
/// <param name="ShownChangedAt">When the card the user was shown had been changed last.</param>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record TerminateContractCommand(Guid Id, DateOnly Day, string Reason, DateTimeOffset ShownChangedAt) : ICommand<Result>;
