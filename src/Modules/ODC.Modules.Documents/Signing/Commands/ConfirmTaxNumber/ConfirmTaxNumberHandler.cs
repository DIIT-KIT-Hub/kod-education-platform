using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Signatures;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// Checks the challenge (in force, issued to this account for the number and the e-mail it holds now), verifies the signature of its
/// data with the machinery of the document signatures (<see cref="ISignatureVerifier"/>: one signer, a qualified signing
/// certificate of the trust list in force, carrying the account's number; the national algorithms by the IIT library)
/// as an enveloped CAdES signature holding exactly those bytes, then binds the number to the account
/// (<see cref="SignerTaxNumbers.ConfirmAsync"/>: refused when another account's owner confirmed it first), keeps the
/// signed statement as evidence, tells the other accounts holding the number and audits it.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="challenges">Reads the challenges.</param>
/// <param name="verifier">Verifies the signature.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ConfirmTaxNumberHandler(
    ICurrentUser currentUser,
    SignerTaxNumbers taxNumbers,
    TaxNumberChallenges challenges,
    ISignatureVerifier verifier,
    TimeProvider timeProvider) : IRequestHandler<ConfirmTaxNumberCommand, Result>
{
    /// <summary>
    /// The error code of a challenge that is not in force, not this account's or not of the number it holds now.
    /// </summary>
    public const string ChallengeInvalidCode = "tax_number_challenge_invalid";

    /// <summary>
    /// How far the signing time in the signature may be from the challenge and the receipt (the browser's clock).
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmTaxNumberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var challenge = challenges.Read(request.Challenge);
        if (challenge is null || challenge.UserId != me)
        {
            return Invalid();
        }

        var account = await taxNumbers.ReadAsync(me, cancellationToken);
        if (!account.IsSuccess)
        {
            return account.Error;
        }

        // An administrator changed the number since the challenge was issued: it confirms nothing now. Nor does a
        // statement naming an address the account no longer has (review R2-W02: the statement names the account by it).
        var (taxNumber, confirmed, email) = account.Value;
        if (!string.Equals(taxNumber, challenge.TaxNumber, StringComparison.Ordinal) || !string.Equals(email, challenge.Email, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid();
        }

        if (confirmed)
        {
            return Result.Success();
        }

        if (Decode(request.Signature) is not { } signature)
        {
            return Error.Validation(Texts.T("Не вдалося прочитати файл підпису."), "signature_unreadable");
        }

        var now = timeProvider.GetUtcNow();
        var statement = challenges.DataOf(challenge);
        var verified = verifier.Verify(new SignatureEvidence(
            SignatureFormat.CAdES,
            statement,
            signature,
            null,
            challenge.IssuedAt - AllowedClockSkew,
            now + AllowedClockSkew,
            now,
            taxNumber,
            NationalSignaturePriority.High,
            Enveloped: true));
        if (!verified.IsSuccess)
        {
            return verified.Error;
        }

        // The statement and the signature are kept as the evidence of the binding (review R2-W02).
        var bound = await taxNumbers.ConfirmAsync(me, taxNumber, verified.Value.Certificate, statement, signature, cancellationToken);
        if (!bound.IsSuccess)
        {
            return bound.Error;
        }

        // Not confirmed by this call: either a parallel confirmation of the same account won (fine), or the number was
        // changed in the meantime (the challenge no longer stands).
        if (bound.Value)
        {
            return Result.Success();
        }

        var after = await taxNumbers.ReadAsync(me, cancellationToken);
        return after.IsSuccess && after.Value.Confirmed && string.Equals(after.Value.TaxNumber, taxNumber, StringComparison.Ordinal)
            ? Result.Success()
            : Invalid();
    }

    /// <summary>
    /// The refusal of a challenge that confirms nothing.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Invalid() => Error.Validation(
        Texts.T("Запит на підтвердження РНОКПП недійсний або застарів. Підтвердьте РНОКПП ще раз."),
        ChallengeInvalidCode);

    /// <summary>
    /// Decodes the base64 of the signature file.
    /// </summary>
    /// <param name="base64">The base64.</param>
    /// <returns>The bytes, or <see langword="null"/> when it is no base64 or empty.</returns>
    private static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(base64);
            return bytes.Length > 0 ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
