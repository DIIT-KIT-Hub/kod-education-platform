using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;

/// <summary>
/// Expands the choice exactly as the start of a round does and tells the numbers alone.
/// </summary>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="recipients">Expands the choice.</param>
internal sealed class CountAcquaintanceRecipientsHandler(AcquaintanceDesk desk, AcquaintanceRecipients recipients)
    : IRequestHandler<CountAcquaintanceRecipientsQuery, Result<AcquaintanceCountDto>>
{
    /// <inheritdoc />
    public async Task<Result<AcquaintanceCountDto>> HandleAsync(CountAcquaintanceRecipientsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = await desk.FindDocumentAsync(request.DocumentId, cancellationToken);
        if (!document.IsSuccess)
        {
            return document.Error;
        }

        var found = await recipients.ExpandAsync(document.Value, request.Recipients, request.RequiresSignature, null, cancellationToken);
        return new AcquaintanceCountDto(found.People.Count, found.Acknowledged, found.WithoutAccess, AcquaintanceRound.MaxRecipients);
    }
}
