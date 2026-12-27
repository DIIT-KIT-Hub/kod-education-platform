using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Makes proposals for a card of what was read in a file: the values of the rules, looked up in the directory and in the
/// register. It writes nothing, and nothing of the text leaves it but the answer to whoever asked.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="matcher">Finds the counterparties.</param>
/// <param name="desk">Whether the user is shown whole taxpayer numbers.</param>
internal sealed class DocumentCapture(OrganizationDbContext db, DocumentVisibility visibility, CounterpartyMatcher matcher, CounterpartyDesk desk)
{
    /// <summary>
    /// How many documents of one index and day are looked at.
    /// </summary>
    private const int MaxAnswered = 5;

    /// <summary>
    /// Makes the proposals.
    /// </summary>
    /// <param name="reading">What was read.</param>
    /// <param name="latest">The latest day the document may have, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    public async Task<CaptureDto> ProposeAsync(CaptureReading reading, DateOnly? latest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (reading.Text is not { } text)
        {
            return new CaptureDto(reading.Source, reading.State, reading.IsTruncated, [], []);
        }

        try
        {
            var found = await FindAsync(text, latest, cancellationToken);
            if (text.IsRecognized)
            {
                found = found.ConvertAll(f => Findings.Recognized(f, reading.Highest));
            }

            return new CaptureDto(reading.Source, reading.State, reading.IsTruncated, await ClassifyAsync(text, reading.Highest, cancellationToken), found.ConvertAll(Describe));
        }
        catch (RegexMatchTimeoutException)
        {
            // A text made to keep the rules busy: the card is filled in by hand.
            return new CaptureDto(reading.Source, CaptureState.Failed, reading.IsTruncated, [], []);
        }
    }

    /// <summary>
    /// The value as people read it.
    /// </summary>
    /// <param name="finding">The value.</param>
    /// <returns>The text.</returns>
    private static string Display(Finding finding) => finding.Field switch
    {
        CapturedField.Date => DocumentFields.Display(new DocumentFieldValue(string.Empty, string.Empty, DocumentFieldKind.Date, finding.Value)),
        CapturedField.Amount => decimal.Parse(finding.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture).ToString("N2", CultureInfo.CurrentCulture),
        _ => finding.Value,
    };

    /// <summary>
    /// Applies the rules, field by field.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="latest">The latest day the document may have.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The values in the order of the fields.</returns>
    private async Task<List<Finding>> FindAsync(CaptureText text, DateOnly? latest, CancellationToken cancellationToken)
    {
        var numbers = Findings.Settle(NumberFinder.Find(text));
        var dates = Findings.Settle(DateFinder.Find(text, numbers, latest));
        var parties = await matcher.FindAsync(text, cancellationToken);
        var accounts = Findings.Settle(IbanFinder.Find(text), isSingle: false);
        var answered = await FindAnsweredAsync(text, cancellationToken);
        return [.. numbers, .. dates, .. parties, .. AmountFinder.Find(text), .. accounts, .. answered];
    }

    /// <summary>
    /// Finds the document of the organization a letter answers. One the user does not see is not told of.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents sent out with that index on that day.</returns>
    private async Task<IReadOnlyList<Finding>> FindAnsweredAsync(CaptureText text, CancellationToken cancellationToken)
    {
        if (NumberFinder.FindReferences(text).FirstOrDefault() is not { } reference)
        {
            return [];
        }

        var ids = await db.DocumentRegistrations.AsNoTracking()
            .Where(r => r.Flow == DocumentFlow.Outgoing && r.Index == reference.Index && r.RegisteredOn == reference.Day)
            .OrderBy(static r => r.DocumentId)
            .Select(static r => r.DocumentId)
            .Take(MaxAnswered)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var seen = await (await visibility.FindAmongAsync(ids, cancellationToken)).Select(static d => d.Id).ToListAsync(cancellationToken);
        return seen.Count == 1
            ? [new Finding(CapturedField.AnswerTo, reference.Index, CaptureLevel.Check, 0, [CaptureReason.InRegister], reference.Line, reference.Start, reference.Length) { DocumentId = seen[0] }]
            : [];
    }

    /// <summary>
    /// Tells the type.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="highest">The highest level a proposal of this text may have.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types authors may choose, one or those equally likely.</returns>
    private async Task<IReadOnlyList<TypeSuggestionDto>> ClassifyAsync(CaptureText text, CaptureLevel highest, CancellationToken cancellationToken)
    {
        var types = await db.DocumentTypes.AsNoTracking()
            .Where(static t => t.IsActive && t.Id != BuiltInDocumentTypes.Other)
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new { t.Id, t.Name, t.IsBuiltIn, t.Signs })
            .ToListAsync(cancellationToken);
        var classified = TypeClassifier.Classify(text, types.Select(static t => new KnownType(t.Id, t.Name, t.Signs ?? BuiltInTypeSigns.Of(t.Id))));
        return
        [
            .. classified.Select(c =>
            {
                var type = types.Find(t => t.Id == c.Id)!;
                return new TypeSuggestionDto(c.Id, DocumentTypeNames.Display(type.Name, type.IsBuiltIn), (CaptureLevel)Math.Max((int)c.Level, (int)highest), c.Signs);
            }),
        ];
    }

    /// <summary>
    /// A value as the reader is shown it.
    /// </summary>
    /// <param name="finding">The value.</param>
    /// <returns>The proposal.</returns>
    private CapturedValueDto Describe(Finding finding)
        => new(
            finding.Field,
            finding.Value,
            Display(finding),
            finding.CounterpartyId,
            finding.DocumentId,
            finding.Level,
            finding.Reasons,
            Snippets.Of(finding, desk.KeepsDirectory));
}
