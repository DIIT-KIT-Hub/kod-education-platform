using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.ResetUserPassword;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
[RequirePermission(Permissions.Users.Security)]
[RequiresStepUp]
public sealed record ResetUserPasswordCommand(Guid Id) : ICommand<Result>;
