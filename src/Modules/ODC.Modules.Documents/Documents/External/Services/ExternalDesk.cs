using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Decides what an invitation opens at this moment. Every address of a person without an account asks it: an invitation that
/// ran out, was ended, belongs to an earlier sending or got a new code opens nothing, and no answer tells which it was.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="packages">Loads the document.</param>
/// <param name="accessor">The request.</param>
/// <param name="options">The settings of the signing.</param>
/// <param name="time">The clock.</param>
internal sealed class ExternalDesk(OrganizationDbContext db, DocumentPackages packages, IHttpContextAccessor accessor, IOptions<ExternalSigningOptions> options, TimeProvider time)
{
    /// <summary>
    /// The code of every refusal of an invitation.
    /// </summary>
    internal const string UnavailableCode = "invitation_unavailable";

    /// <summary>
    /// The code of the refusal of somebody who has not shown their key yet.
    /// </summary>
    internal const string UnprovenCode = "external_identification_required";

    /// <summary>
    /// The answer to a visit that opens nothing any more.
    /// </summary>
    /// <returns>The error (401).</returns>
    public static Error Closed() => new(UnavailableCode, UnavailableMessage(), ErrorType.Unauthorized);

    /// <summary>
    /// The answer to a code that opens nothing.
    /// </summary>
    /// <returns>The error (404).</returns>
    public static Error Unknown() => new(UnavailableCode, UnavailableMessage(), ErrorType.NotFound);

    /// <summary>
    /// The invitation of the request.
    /// </summary>
    /// <param name="proven">Whether only a person who proved who they are is let in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitation with its document, tracked, or the refusal.</returns>
    public async Task<Result<ExternalCase>> FindAsync(bool proven, CancellationToken cancellationToken)
    {
        if (ExternalSessions.Of(accessor.HttpContext) is not { } session)
        {
            return Closed();
        }

        var id = session.InvitationId;
        if (await LoadAsync(i => i.Id == id, cancellationToken) is not { } found || !found.Invitation.HasCode(session.CodeHash))
        {
            return Closed();
        }

        return proven && session.ProvenAs is null
            ? new Error(UnprovenCode, Texts.T("Спершу підтвердьте ключем, що запрошення надіслано саме Вам."), ErrorType.Forbidden)
            : found;
    }

    /// <summary>
    /// The invitation a code opens.
    /// </summary>
    /// <param name="hash">The hash of the code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitation, or <see langword="null"/>.</returns>
    public async Task<Guid?> FindByCodeAsync(string hash, CancellationToken cancellationToken)
        => (await LoadAsync(i => i.CodeHash == hash, cancellationToken))?.Invitation.Id;

    /// <summary>
    /// The refusal in the words of the page.
    /// </summary>
    /// <returns>The text.</returns>
    private static string UnavailableMessage()
        => Texts.T("За цим кодом немає чинного запрошення. Перевірте код або попросіть відправника надіслати нове запрошення.");

    /// <summary>
    /// Loads an invitation with its document when it opens something now.
    /// </summary>
    /// <param name="which">Which invitation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitation, or <see langword="null"/>.</returns>
    private async Task<ExternalCase?> LoadAsync(Expression<Func<ExternalInvitation, bool>> which, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled || await db.Set<ExternalInvitation>().FirstOrDefaultAsync(which, cancellationToken) is not { } invitation)
        {
            return null;
        }

        var package = await packages.LoadAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures), invitation.DocumentId, cancellationToken);
        return package is not null && package.Main.FindInvited(invitation.InvitedSignerId) is { } signer && Stands(invitation, package.Main)
            ? new ExternalCase(invitation, package, signer)
            : null;
    }

    /// <summary>
    /// Whether an invitation opens its document now: while the very sending it was made for awaits the person, and for some
    /// days after they signed.
    /// </summary>
    /// <param name="invitation">The invitation.</param>
    /// <param name="document">The document.</param>
    /// <returns><see langword="true"/> while it does.</returns>
    private bool Stands(ExternalInvitation invitation, Document document)
    {
        var now = time.GetUtcNow();
        if (invitation.IsLive)
        {
            return invitation.ExpiresAt > now && invitation.SentAt == document.SubmittedAt && ExternalInvitations.IsAwaited(document, invitation.InvitedSignerId);
        }

        return invitation is { State: ExternalInvitationState.Signed, EndedAt: { } signedAt }
            && signedAt.AddDays(options.Value.AccessAfterDecisionDays) > now
            && document.IsSent
            && document.Signatures.Any(s => s.InvitedSignerId == invitation.InvitedSignerId);
    }
}
