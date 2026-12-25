using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;

/// <summary>
/// Adds to a round the people who joined its units, positions and groups since it began.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record AddNewEmployeesCommand(Guid DocumentId, Guid RoundId) : ICommand<Result>;
