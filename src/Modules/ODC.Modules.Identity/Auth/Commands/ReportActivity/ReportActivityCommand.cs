using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.ReportActivity;

/// <summary>
/// The person was active: their sign-in goes on for the idle timeout from then.
/// </summary>
/// <param name="SignInId">The sign-in of the request.</param>
/// <param name="SecondsAgo">How many seconds ago they were.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record ReportActivityCommand(Guid SignInId, int SecondsAgo) : ICommand<Result<SessionDto>>;
