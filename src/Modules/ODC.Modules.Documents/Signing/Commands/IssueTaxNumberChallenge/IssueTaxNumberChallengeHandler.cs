using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;

/// <summary>
/// Reads the account's taxpayer number: none refuses (<see cref="SignerTaxNumbers.RequiredCode"/>), a confirmed one needs
/// nothing more, an unconfirmed one gets a challenge to sign. Whether another account confirmed the number is not told
/// here (only after a verified signature: <c>ConfirmTaxNumber</c>). The statement names the account by its e-mail, so a
/// challenge is issued only for an address its owner proved (review R2-Y01, <see cref="SignerTaxNumbers.EmailUnconfirmedCode"/>):
/// an administrator who put another person's address on a stooge account gets no statement naming it.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="challenges">Issues the challenges.</param>
internal sealed class IssueTaxNumberChallengeHandler(ICurrentUser currentUser, SignerTaxNumbers taxNumbers, TaxNumberChallenges challenges)
    : IRequestHandler<IssueTaxNumberChallengeCommand, Result<TaxNumberChallengeDto>>
{
    /// <inheritdoc />
    public async Task<Result<TaxNumberChallengeDto>> HandleAsync(IssueTaxNumberChallengeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var account = await taxNumbers.ReadAsync(me, cancellationToken);
        if (!account.IsSuccess)
        {
            return account.Error;
        }

        if (account.Value.Confirmed)
        {
            return new TaxNumberChallengeDto(true, null, null, null);
        }

        if (!account.Value.EmailConfirmed)
        {
            return SignerTaxNumbers.EmailUnconfirmed();
        }

        // The statement names the cabinet, the number and the account by its e-mail (review R2-W02); the browser shows it
        // whole and signs exactly these bytes only after the owner agreed to it.
        var (token, challenge) = challenges.Issue(me, account.Value.TaxNumber, account.Value.Email);
        return new TaxNumberChallengeDto(false, token, Convert.ToBase64String(TaxNumberChallenges.DataOf(challenge)), challenge.IssuedAt + TaxNumberChallenges.Lifetime);
    }
}
