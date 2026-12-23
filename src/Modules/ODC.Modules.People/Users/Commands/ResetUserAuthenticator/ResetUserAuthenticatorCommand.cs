using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.ResetUserAuthenticator;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
[RequirePermission(Permissions.Users.Security)]
[RequiresStepUp]
public sealed record ResetUserAuthenticatorCommand(Guid Id) : ICommand<Result>;
