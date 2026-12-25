using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Letterheads.Commands.DeleteLetterhead;

/// <summary>
/// Deletes a letterhead no type prints on.
/// </summary>
/// <param name="Id">The letterhead.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record DeleteLetterheadCommand(Guid Id) : ICommand<Result>;
