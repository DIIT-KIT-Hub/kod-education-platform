using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;

/// <summary>
/// Records that a contract was carried out.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Day">The day.</param>
/// <param name="Note">A note.</param>
/// <param name="ShownChangedAt">When the card the user was shown had been changed last.</param>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record CompleteContractCommand(Guid Id, DateOnly Day, string? Note, DateTimeOffset ShownChangedAt) : ICommand<Result>;
