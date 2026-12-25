using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// Records that an appeal was sent on to the body it belongs to, which closes it here.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Addressee">The body.</param>
/// <param name="Day">The day it was sent on.</param>
/// <param name="Note">What else is worth knowing.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record RedirectAppealCommand(Guid Id, string Addressee, DateOnly Day, string? Note, int Revision) : ICommand<Result>;
