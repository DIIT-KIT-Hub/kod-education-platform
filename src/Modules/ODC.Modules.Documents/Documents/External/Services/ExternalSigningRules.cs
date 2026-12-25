using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// When an invited person may take the signing turn and sign: as a member, but no refusal names anybody else of the route.
/// </summary>
internal static class ExternalSigningRules
{
    /// <summary>
    /// The refusal of an invited person who cannot sign now.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public static Error? Refuse(Document document, Guid invitedSignerId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.IsAwaiting(invitedSignerId, ParticipantRole.Sign))
        {
            return Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
        }

        return document.IsSigningTurnHeldByOther(invitedSignerId, now)
            ? Error.Conflict(Texts.T("Документ зараз підписує інша особа. Додати свій підпис можна буде, щойно вона завершить."), DocumentService.SigningTurnErrorCode)
            : null;
    }
}
