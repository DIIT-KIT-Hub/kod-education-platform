using System.Security.Cryptography;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Reporting;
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
/// <param name="invitations">Says whether a person with a certificate issued in the EU may still sign.</param>
/// <param name="writer">Writes the statement such a person signs as a PDF.</param>
internal sealed class IssueExternalChallengeHandler(ExternalDesk desk, OrganizationContext organization, ExternalChallenges challenges, ExternalInvitations invitations, IReportWriter writer)
    : IRequestHandler<IssueExternalChallengeCommand, Result<ExternalChallengeDto>>
{
    /// <summary>
    /// The name of the statement's PDF, without its extension.
    /// </summary>
    private const string PdfName = "statement";

    /// <summary>
    /// The name of the statement's text file.
    /// </summary>
    private const string TextFileName = "statement.txt";

    /// <inheritdoc />
    public async Task<Result<ExternalChallengeDto>> HandleAsync(IssueExternalChallengeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        if (found.Value.Signer.IsEuropean)
        {
            return await IssueEuropeanAsync(found.Value, cancellationToken);
        }

        var (token, challenge) = challenges.Issue(found.Value.Invitation.Id, organization.Require().Name);
        return new ExternalChallengeDto(token, Convert.ToBase64String(ExternalChallenges.DataOf(challenge)), challenge.IssuedAt + ExternalChallenges.Lifetime, null, null, null);
    }

    /// <summary>
    /// Makes the statement of a person who signs in a program of their own: a file in the format of the document's route —
    /// a PDF for PAdES, whose length and digest the token keeps, or a text for an ASiC-E container.
    /// </summary>
    /// <param name="invited">The invitation with its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement, or the refusal.</returns>
    private async Task<Result<ExternalChallengeDto>> IssueEuropeanAsync(ExternalCase invited, CancellationToken cancellationToken)
    {
        var document = invited.Document;
        if (invitations.CheckEuropean(named: true, document.SignatureInternational) is { } refused)
        {
            return refused;
        }

        var challenge = challenges.Begin(invited.Invitation.Id, organization.Require().Name);
        if (document.SignatureFormat != SignatureFormat.PAdES)
        {
            challenge = challenge with { Format = document.SignatureFormat };
            return Answer(challenge, ExternalChallenges.EuropeanDataOf(challenge), TextFileName, "text/plain");
        }

        var written = await writer.WriteAsync(ExternalChallenges.EuropeanPaperOf(challenge), PdfName, cancellationToken);
        if (!written.IsSuccess)
        {
            return written.Error;
        }

        await using var content = written.Value.Content;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        var file = copy.ToArray();
        challenge = challenge with { Format = SignatureFormat.PAdES, Length = file.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(file)) };
        return Answer(challenge, file, PdfName + ".pdf", "application/pdf");
    }

    /// <summary>
    /// The answer with a statement to download.
    /// </summary>
    /// <param name="challenge">The statement.</param>
    /// <param name="file">Its file.</param>
    /// <param name="name">The name to save it under.</param>
    /// <param name="contentType">Its content type.</param>
    /// <returns>The answer.</returns>
    private ExternalChallengeDto Answer(ExternalChallenge challenge, byte[] file, string name, string contentType)
        => new(challenges.Seal(challenge), Convert.ToBase64String(file), challenge.IssuedAt + ExternalChallenges.LifetimeOf(challenge), challenge.Format, name, contentType);
}
