using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record SignOutEverywhereCommand : ICommand<Result>;
