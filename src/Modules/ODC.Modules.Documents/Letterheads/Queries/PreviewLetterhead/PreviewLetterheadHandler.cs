using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Queries.PreviewLetterhead;

/// <summary>
/// Writes the sample with the writer the documents are made with, so it shows what will be printed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="lane">The server's places for making files.</param>
internal sealed class PreviewLetterheadHandler(OrganizationDbContext db, ConversionLane lane) : IRequestHandler<PreviewLetterheadQuery, Result<byte[]>>
{
    /// <summary>
    /// The heading of the sample; an official document is Ukrainian whatever the language of the interface.
    /// </summary>
    private const string Title = "Про зразок документа";

    /// <summary>
    /// The text of the sample.
    /// </summary>
    private const string Text = "<p>Це зразок тексту документа. Він показує поля сторінки, абзацний відступ і розміщення реквізитів бланка.</p>"
        + "<p>Дату, реєстраційний індекс, адресата й підписантів кабінет бере з документа.</p>";

    /// <inheritdoc />
    public async Task<Result<byte[]>> HandleAsync(PreviewLetterheadQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var root = await db.OrganizationUnits.AsNoTracking()
            .Where(static u => u.ParentId == null)
            .Select(static u => new { u.Name, u.Edrpou })
            .FirstAsync(cancellationToken);
        using var turn = await lane.EnterAsync(cancellationToken);
        return turn is null
            ? ConversionLane.Busy()
            : await DomainErrors.RunGuardedAsync<byte[]>(() => Task.FromResult<Result<byte[]>>(Write(request.Content, root.Name, root.Edrpou)));
    }

    /// <summary>
    /// Writes the sample.
    /// </summary>
    /// <param name="content">What the letterhead prints.</param>
    /// <param name="organization">The organization in the structure.</param>
    /// <param name="edrpou">Its code.</param>
    /// <returns>The PDF.</returns>
    private static byte[] Write(LetterheadContent content, string organization, string? edrpou)
    {
        var letterhead = new Letterhead(Title, content);
        var isLetter = letterhead.Kind == LetterheadKind.Letter;
        var sample = LetterheadTextReader.Head(letterhead, organization, "Структурний підрозділ", edrpou) with
        {
            Kind = letterhead.Kind == LetterheadKind.General ? "Назва виду документа" : letterhead.KindName ?? string.Empty,
            Place = isLetter ? string.Empty : "Місце складання",
            HasRegistration = true,
            HasHeading = true,
            Addressees = isLetter ? ["Назва установи,\nякій адресовано лист"] : [],
            Reference = isLetter ? new LetterheadReference(string.Empty, string.Empty) : null,
            Signers = [new LetterheadSigner("Посада", "Ім'я ПРІЗВИЩЕ")],
            Executor = isLetter ? "Прізвище Ім'я" : string.Empty,
        };
        return TextDocumentPdf.Write(new TextDocument(Title, string.Empty, null, organization, Text, sample), PdfFonts.Embedded);
    }
}
