using ODC.Modules.Documents.Letterheads.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Letterheads.Commands.CreateLetterhead;

/// <summary>
/// Adds a letterhead.
/// </summary>
/// <param name="Name">The name it is chosen by.</param>
/// <param name="Content">What it prints.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record CreateLetterheadCommand(string Name, LetterheadContent Content) : ICommand<Result<Guid>>;
