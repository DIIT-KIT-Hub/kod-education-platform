using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// A pending sign-in held by the request that checks its second factor (<see cref="Services.SignInFlow.HoldAsync"/>).
/// </summary>
/// <param name="User">The user who passed the password step.</param>
/// <param name="Token">The <c>2fa+jwt</c> token of the pending sign-in.</param>
internal sealed record PendingSecondFactor(User User, PendingSignInToken Token);
