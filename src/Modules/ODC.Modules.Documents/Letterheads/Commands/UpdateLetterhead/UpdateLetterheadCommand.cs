using ODC.Modules.Documents.Letterheads.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;

/// <summary>
/// Changes a letterhead. The files made before stay as they are: one is made anew only when its author makes it.
/// </summary>
/// <param name="Id">The letterhead.</param>
/// <param name="Name">The name it is chosen by.</param>
/// <param name="IsActive">Whether a type may choose it.</param>
/// <param name="Content">What it prints.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record UpdateLetterheadCommand(Guid Id, string Name, bool IsActive, LetterheadContent Content) : ICommand<Result>;
