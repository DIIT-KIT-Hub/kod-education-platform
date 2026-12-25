using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;

/// <summary>
/// Makes the statement the holder of a code signs to show whose key they have.
/// </summary>
[NoPermission("the holder of an invitation's code; the handler checks that the invitation stands")]
public sealed record IssueExternalChallengeCommand : ICommand<Result<ExternalChallengeDto>>;
