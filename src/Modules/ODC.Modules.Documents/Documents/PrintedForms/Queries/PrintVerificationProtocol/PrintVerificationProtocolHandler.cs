using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.PrintedForms.Services;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;

/// <summary>
/// Reads the protocol as its page does — the rules of who sees what are its own — and lays it out.
/// </summary>
/// <param name="protocols">Reads the protocol.</param>
/// <param name="writer">Writes the PDF.</param>
internal sealed class PrintVerificationProtocolHandler(IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>> protocols, IReportWriter writer)
    : IRequestHandler<PrintVerificationProtocolQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(PrintVerificationProtocolQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var read = await protocols.HandleAsync(new GetDocumentVerificationQuery(request.DocumentId), cancellationToken);
        return read.IsSuccess
            ? await writer.WriteAsync(Compose(read.Value), PrintedBlocks.FileName("protocol", read.Value.RegistrationNumber), cancellationToken)
            : read.Error;
    }

    /// <summary>
    /// Lays the protocol out.
    /// </summary>
    /// <param name="protocol">The protocol.</param>
    /// <returns>The sheet.</returns>
    private static ReportPaper Compose(DocumentVerificationDto protocol)
    {
        var prepared = ReportValues.Moment(protocol.PreparedAt);
        var lead = protocol.ImportedSignatures is null
            ? Texts.T("Що сервер кабінету встановив, коли отримав кожен підпис. Протокол складено {0}, підписи повторно не перевірялися.", prepared)
            : Texts.T("Що сервер кабінету встановив під час останньої перевірки підписів. Протокол складено {0}.", prepared);
        var facts = new ReportFactList()
            .Add(Texts.T("Реєстраційний номер"), protocol.RegistrationNumber)
            .Add(Texts.T("Додаток до документа №"), protocol.MainDocumentNumber)
            .Add(Texts.T("Профіль"), protocol.International ? Texts.T("для ЄС") : null)
            .AddFile(protocol.File)
            .Items;
        IReadOnlyList<ReportBlock> blocks =
        [
            new ReportText(lead, IsMuted: true),
            .. PrintedBlocks.Annulment(protocol.AnnulledAt, protocol.AnnulmentActNumber),
            new ReportFacts(facts),
            .. protocol.ImportedSignatures is { } imported ? PrintedBlocks.Imported(imported) : Signatures(protocol.Signatures),
            .. Annulled(protocol.AnnulledSignatures),
            .. PrintedBlocks.Annexes(protocol.Annexes),
        ];
        return new ReportPaper(Texts.T("Протокол перевірки"), protocol.Title, blocks, PrintedBlocks.MarkOf(protocol.AnnulledAt));
    }

    /// <summary>
    /// The signatures that count.
    /// </summary>
    /// <param name="signatures">The signatures.</param>
    /// <returns>The blocks.</returns>
    private static IEnumerable<ReportBlock> Signatures(IReadOnlyList<SignatureEvidenceDto> signatures)
    {
        yield return new ReportHeading(Texts.T("Підписи"));
        if (signatures.Count == 0)
        {
            yield return new ReportText(Texts.T("Чинних підписів немає."));
        }

        foreach (var signature in signatures)
        {
            yield return Describe(signature);
        }
    }

    /// <summary>
    /// The signatures that count no more.
    /// </summary>
    /// <param name="signatures">The signatures.</param>
    /// <returns>The blocks, none when nothing was annulled.</returns>
    private static IEnumerable<ReportBlock> Annulled(IReadOnlyList<SignatureEvidenceDto> signatures)
    {
        if (signatures.Count == 0)
        {
            yield break;
        }

        yield return new ReportHeading(Texts.T("Анульовані підписи"));
        foreach (var signature in signatures)
        {
            yield return Describe(signature);
        }
    }

    /// <summary>
    /// What the cabinet keeps of one signature.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The block.</returns>
    private static ReportRecord Describe(SignatureEvidenceDto signature)
    {
        var certificate = signature.Certificate;
        var isSeal = signature.Kind == SignatureKind.Seal;
        var reason = signature.AnnulmentReason is { } why ? SignatureNames.Of(why) : string.Empty;
        return new ReportRecord(
            PrintedBlocks.TitleOf(signature.Kind, signature.UserName, signature.OrganizationName),
            new ReportFactList()
                .Add(Texts.T("Код ЄДРПОУ"), isSeal ? signature.OrganizationCode : null)
                .Add(Texts.T("Печатку наклав(ла)"), isSeal ? signature.UserName : null)
                .Add(Texts.T("Анульовано"), signature.AnnulledAt is { } annulled ? $"{ReportValues.Moment(annulled)}: {reason}" : null)
                .Add(Texts.T("Діє за (заміщення)"), signature.ActedFor)
                .Add(Texts.T("Результат перевірки"), SignatureNames.Of(signature.Check))
                .Add(signature.Check == SignatureCheck.Server ? Texts.T("Отримано й перевірено") : Texts.T("Отримано"), signature.ReceivedAt is { } received ? ReportValues.Moment(received) : null)
                .Add(Texts.T("Час підписання"), ReportValues.Moment(signature.SignedAt))
                .Add(Texts.T("Звідки відомий час"), NameOf(signature.TimeSource))
                .Add(Texts.T("Власник сертифіката"), certificate.SubjectFullName)
                .Add(Texts.T("Організація в сертифікаті"), certificate.SubjectOrganization)
                .Add(Texts.T("Сертифікат видав"), certificate.IssuerName)
                .Add(Texts.T("Серійний номер"), certificate.SerialNumber)
                .Add(Texts.T("Строк дії сертифіката"), PrintedBlocks.TermOf(certificate.ValidFrom, certificate.ValidTo))
                .Add(Texts.T("Рівень підпису"), SignatureNames.Of(signature.Format, signature.Level))
                .Add(Texts.T("Розміщення підпису"), SignatureNames.Of(signature.Packaging))
                .Add(Texts.T("SHA-256 підписаного файлу"), signature.SignedFileSha256)
                .Items,
            signature.AnnulledAt is null ? ReportTone.Neutral : ReportTone.Refused,
            signature.AnnulledAt is null ? null : Texts.T("Анульовано"));
    }

    /// <summary>
    /// Where the signing time came from.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The words.</returns>
    private static string NameOf(SigningTimeSource source) => source switch
    {
        SigningTimeSource.TimeStamp => Texts.T("Кваліфікована позначка часу в підписі, перевірена сервером"),
        SigningTimeSource.SignatureAttribute => Texts.T("Час, який записав у підпис комп'ютер підписанта. Позначки часу в підписі немає"),
        SigningTimeSource.Receipt => Texts.T("Час, коли сервер отримав підпис. Позначки часу в підписі немає"),
        _ => Texts.T("Джерело часу не збережено"),
    };
}
