using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;

/// <summary>
/// Makes the statement the author of a resolution signs.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record IssueResolutionStatementCommand(Guid Id, int Revision) : ICommand<Result<ResolutionStatementDto>>;
