using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;

/// <summary>
/// Handles <see cref="IssueExternalChallengeCommand"/>.
/// </summary>
/// <param name="desk">Checks the invitation.</param>
/// <param name="organization">The organization that invited.</param>
/// <param name="challenges">Makes the statement.</param>
internal sealed class IssueExternalChallengeHandler(ExternalDesk desk, OrganizationContext organization, ExternalChallenges challenges)
    : IRequestHandler<IssueExternalChallengeCommand, Result<ExternalChallengeDto>>
{
    /// <inheritdoc />
    public async Task<Result<ExternalChallengeDto>> HandleAsync(IssueExternalChallengeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (token, challenge) = challenges.Issue(found.Value.Invitation.Id, organization.Require().Name);
        return new ExternalChallengeDto(token, Convert.ToBase64String(ExternalChallenges.DataOf(challenge)), challenge.IssuedAt + ExternalChallenges.Lifetime);
    }
}
