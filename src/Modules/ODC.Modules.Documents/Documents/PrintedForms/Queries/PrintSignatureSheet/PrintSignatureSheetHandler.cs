using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.PrintedForms.Services;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;

/// <summary>
/// Reads the document, its public code and its protocol as their own pages do — the rules of who sees what are theirs —
/// and lays them out.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="documents">Reads the document as the person sees it.</param>
/// <param name="protocols">Reads the annexes and the signatures of an imported document.</param>
/// <param name="codes">Reads the public code.</param>
/// <param name="writer">Writes the PDF.</param>
internal sealed class PrintSignatureSheetHandler(
    OrganizationDbContext db,
    IRequestHandler<GetDocumentQuery, Result<DocumentDetailsDto>> documents,
    IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>> protocols,
    IRequestHandler<GetVerificationCodeQuery, Result<DocumentVerificationCodeDto>> codes,
    IReportWriter writer) : IRequestHandler<PrintSignatureSheetQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(PrintSignatureSheetQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything is read first, at one moment; the file is written after the reads ended.
        var read = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request.DocumentId, token), cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var (document, protocol, address) = read.Value;
        return await writer.WriteAsync(Compose(document, protocol, address), PrintedBlocks.FileName("signatures", document.RegistrationNumber), cancellationToken);
    }

    /// <summary>
    /// Lays the sheet out.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="protocol">Its protocol, read for the annexes and for an imported document.</param>
    /// <param name="address">The public address that verifies it, when a code is in force.</param>
    /// <returns>The sheet.</returns>
    private static ReportPaper Compose(DocumentDetailsDto document, DocumentVerificationDto? protocol, string? address)
    {
        var participants = document.Stages.SelectMany(static s => s.Participants).ToList();
        List<ReportBlock> blocks =
        [
            new ReportText(Texts.T("Додаток до паперової копії електронного документа"), IsMuted: true),
            .. PrintedBlocks.Annulment(document.Annulment?.AnnulledAt, document.Annulment?.ActNumber),
            new ReportFacts(Describe(document)),
            .. protocol?.ImportedSignatures is { } imported ? PrintedBlocks.Imported(imported) : Signatures(document, participants),
            .. Decisions(participants),
            .. PrintedBlocks.Annexes(protocol?.Annexes ?? []),
        ];
        if (address is not null)
        {
            blocks.Add(new ReportCode(address, Texts.T("Щоб перевірити документ, відскануйте QR-код або відкрийте адресу:")));
        }

        blocks.Add(new ReportText(Texts.T("Цей папір — копія. Оригіналом є електронний документ із накладеними на нього електронними підписами."), IsMuted: true));
        return new ReportPaper(Texts.T("Аркуш підписів"), document.Title, blocks, PrintedBlocks.MarkOf(document.Annulment?.AnnulledAt));
    }

    /// <summary>
    /// The facts of the document; its title stands above them.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The facts.</returns>
    private static IReadOnlyList<ReportFact> Describe(DocumentDetailsDto document)
    {
        // A number given at once is of the moment the document was created.
        var isCreation = document.RegisteredOn is not null || document.RegistrationNumber is null;
        return new ReportFactList()
            .Add(Texts.T("Реєстраційний номер"), document.RegistrationNumber)
            .Add(Texts.T("Додаток до документа №"), document.MainDocument?.RegistrationNumber)
            .Add(Texts.T("Вид документа"), document.Type.Name)
            .Add(Texts.T("Дата реєстрації"), document.RegisteredOn is { } day ? ReportValues.Day(day) : null)
            .Add(isCreation ? Texts.T("Створено") : Texts.T("Дата реєстрації"), ReportValues.Moment(document.CreatedAt))
            .Add(Texts.T("Статус"), DocumentNames.Of(document.Status))
            .Add(Texts.T("Профіль"), document.Signature.International ? Texts.T("для ЄС") : null)
            .AddFile(document.File)
            .Items;
    }

    /// <summary>
    /// The signatures that count.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="participants">Everybody on its route.</param>
    /// <returns>The blocks.</returns>
    private static IEnumerable<ReportBlock> Signatures(DocumentDetailsDto document, List<DocumentParticipantDto> participants)
    {
        yield return new ReportHeading(Texts.T("Підписи"));
        if (document.Signatures.Count == 0)
        {
            yield return new ReportText(Texts.T("Документ ще ніхто не підписав."));
        }

        foreach (var signature in document.Signatures)
        {
            var signer = participants.Find(p => p.UserId == signature.UserId);
            var isSeal = signature.Kind == SignatureKind.Seal;
            yield return new ReportRecord(PrintedBlocks.TitleOf(signature.Kind, signature.UserName, signature.OrganizationName), new ReportFactList()
                .Add(Texts.T("Код ЄДРПОУ"), isSeal ? signature.OrganizationCode : null)
                .Add(Texts.T("Печатку наклав(ла)"), isSeal ? signature.UserName : null)
                .Add(Texts.T("Посада"), signer?.Position)
                .Add(Texts.T("Діє за (заміщення)"), signature.ActedFor)
                .Add(Texts.T("Роль"), SignatureNames.Of(signer?.Role ?? (isSeal ? ParticipantRole.Seal : ParticipantRole.Sign)))
                .Add(isSeal ? Texts.T("Час накладання") : Texts.T("Час підписання"), ReportValues.Moment(signature.SignedAt))
                .Add(Texts.T("Сертифікат видав"), signature.Certificate.IssuerName)
                .Add(Texts.T("Серійний номер"), signature.Certificate.SerialNumber)
                .Add(Texts.T("Рівень підпису"), SignatureNames.Of(signature.Format, signature.Level))
                .Add(Texts.T("Перевірка"), SignatureNames.Of(signature.Check))
                .Items);
        }

        if (document.AnnulledSignatures.Count > 0)
        {
            yield return new ReportText(Texts.T("Анульовано підписів після змін документа: {0}", document.AnnulledSignatures.Count.ToString(CultureInfo.CurrentCulture)));
        }
    }

    /// <summary>
    /// The approvals and the acknowledgements.
    /// </summary>
    /// <param name="participants">Everybody on the route.</param>
    /// <returns>The blocks, none when nobody approved or acknowledged the document.</returns>
    private static IEnumerable<ReportBlock> Decisions(List<DocumentParticipantDto> participants)
    {
        var decided = participants.FindAll(static p => p.Status is SignerStatus.Approved or SignerStatus.Acknowledged);
        if (decided.Count == 0)
        {
            yield break;
        }

        yield return new ReportHeading(Texts.T("Погодження та ознайомлення"));
        foreach (var participant in decided)
        {
            yield return new ReportRecord(
                participant.ActedBy ?? participant.FullName,
                new ReportFactList()
                    .Add(Texts.T("Діє за (заміщення)"), participant.ActedBy is null ? null : participant.FullName)
                    .Add(Texts.T("Посада"), participant.ActedBy is null ? participant.Position : null)
                    .Add(Texts.T("Час рішення"), participant.DecidedAt is { } moment ? ReportValues.Moment(moment) : null)
                    .Items,
                ReportTone.Done,
                participant.Status == SignerStatus.Approved ? Texts.T("Погоджено") : Texts.T("Ознайомлено"));
        }
    }

    /// <summary>
    /// Reads what the page of the sheet reads.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, its protocol when the sheet needs it and the public address, or why there is no sheet: one
    /// without its annexes or its code could not be verified.</returns>
    private async Task<Result<(DocumentDetailsDto Document, DocumentVerificationDto? Protocol, string? Address)>> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await documents.HandleAsync(new GetDocumentQuery(id) { IsQuiet = true }, cancellationToken);
        if (!document.IsSuccess)
        {
            return document.Error;
        }

        var code = await codes.HandleAsync(new GetVerificationCodeQuery(id), cancellationToken);
        if (!code.IsSuccess)
        {
            return code.Error;
        }

        DocumentVerificationDto? protocol = null;
        if (document.Value.AnnexCount > 0 || document.Value.Origin == DocumentOrigin.Imported)
        {
            var read = await protocols.HandleAsync(new GetDocumentVerificationQuery(id), cancellationToken);
            if (!read.IsSuccess)
            {
                return read.Error;
            }

            protocol = read.Value;
        }

        return (document.Value, protocol, code.Value.Address);
    }
}
