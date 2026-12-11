using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;

/// <summary>
/// Issues a challenge whose signature with the person's key binds their taxpayer number (РНОКПП) to their account
/// (review R2-V01), or tells that it is bound already.
/// </summary>
[NoPermission("The person's own account: the challenge names only their account and the number entered in it.")]
public sealed record IssueTaxNumberChallengeCommand : ICommand<Result<TaxNumberChallengeDto>>;
