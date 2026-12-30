using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Platform.Infrastructure.Reporting;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.PrintedForms.Services;

/// <summary>
/// The parts the printed sheets of a document share.
/// </summary>
internal static class PrintedBlocks
{
    /// <summary>
    /// The name of a file: what the sheet is and the number of its document, of which Latin letters and digits stay.
    /// </summary>
    /// <param name="sheet">What the sheet is, in Latin letters.</param>
    /// <param name="number">The registration number of the document, if it has one.</param>
    /// <returns>The name without an extension.</returns>
    public static string FileName(string sheet, string? number)
    {
        var characters = (number ?? string.Empty).Select(static c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        var parts = new string(characters).Split('-', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? sheet : $"{sheet}-{string.Join('-', parts)}";
    }

    /// <summary>
    /// The word across the head of the sheet of an annulled document.
    /// </summary>
    /// <param name="annulledAt">When it was annulled, if it was.</param>
    /// <returns>The word, or <see langword="null"/> for a document in force.</returns>
    public static string? MarkOf(DateTimeOffset? annulledAt) => annulledAt is null ? null : DocumentNames.Of(DocumentStatus.Annulled);

    /// <summary>
    /// Says that a document was annulled: whoever holds the paper must not take it for one in force.
    /// </summary>
    /// <param name="annulledAt">When it was annulled, if it was.</param>
    /// <param name="actNumber">The number of the act.</param>
    /// <returns>The blocks, none for a document in force.</returns>
    public static IEnumerable<ReportBlock> Annulment(DateTimeOffset? annulledAt, string? actNumber)
    {
        if (annulledAt is not { } moment)
        {
            yield break;
        }

        yield return new ReportHeading(Texts.T("Документ анульовано"));
        yield return new ReportText(Texts.T("За згодою сторін він не чинний з {0}.", ReportValues.Moment(moment)));
        if (!string.IsNullOrEmpty(actNumber))
        {
            yield return new ReportText(Texts.T("Акт про анулювання № {0}", actNumber));
        }
    }

    /// <summary>
    /// The file a sheet is about.
    /// </summary>
    /// <param name="facts">The facts it is added to.</param>
    /// <param name="file">The file.</param>
    /// <returns>The facts.</returns>
    public static ReportFactList AddFile(this ReportFactList facts, DocumentFileInfoDto file)
        => facts
            .Add(Texts.T("Файл"), file.FileName)
            .Add(Texts.T("Розмір файлу"), ReportValues.Size(file.Size))
            .Add("SHA-256", file.Sha256);

    /// <summary>
    /// Whose signature it is: the person, or the organization of a seal.
    /// </summary>
    /// <param name="kind">Whether it is a seal.</param>
    /// <param name="person">Who made it.</param>
    /// <param name="organization">The organization in the certificate of the seal.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(SignatureKind kind, string person, string? organization)
        => kind == SignatureKind.Seal ? Texts.T("Печатка організації «{0}»", organization ?? string.Empty) : person;

    /// <summary>
    /// The time a certificate is in force.
    /// </summary>
    /// <param name="from">Its beginning.</param>
    /// <param name="to">Its end.</param>
    /// <returns>The text, or <see langword="null"/> when either is not known.</returns>
    public static string? TermOf(DateTimeOffset? from, DateTimeOffset? to)
        => from is { } first && to is { } last ? $"{ReportValues.Day(first)} — {ReportValues.Day(last)}" : null;

    /// <summary>
    /// The annexes: the file each one is, by its SHA-256, and where it is verified.
    /// </summary>
    /// <param name="annexes">The annexes the reader sees.</param>
    /// <returns>The blocks, none for a document without any.</returns>
    public static IEnumerable<ReportBlock> Annexes(IReadOnlyList<VerificationAnnexDto> annexes)
    {
        if (annexes.Count == 0)
        {
            yield break;
        }

        yield return new ReportHeading(Texts.T("Додатки"));
        foreach (var annex in annexes)
        {
            yield return new ReportRecord(annex.Title, new ReportFactList()
                .Add(Texts.T("Реєстраційний номер"), annex.RegistrationNumber)
                .AddFile(annex.File)
                .Add(Texts.T("Чинних підписів"), annex.SignatureCount.ToString(CultureInfo.CurrentCulture))
                .Add(Texts.T("Адреса перевірки"), annex.VerificationAddress)
                .Items);
        }
    }

    /// <summary>
    /// The signatures of an imported document with the verdicts of the last check.
    /// </summary>
    /// <param name="signatures">The signatures.</param>
    /// <returns>The blocks.</returns>
    public static IEnumerable<ReportBlock> Imported(IReadOnlyList<ImportedSignatureDto> signatures)
    {
        yield return new ReportHeading(Texts.T("Підписи, зроблені поза кабінетом"));
        yield return new ReportText(Texts.T("Документ підписали в іншому сервісі й імпортували до кабінету. Нижче — що сервер зміг підтвердити під час останньої перевірки."));
        foreach (var signature in signatures)
        {
            yield return new ReportRecord(
                signature.SignerName,
                new ReportFactList()
                    .Add(Texts.T("Пояснення"), ImportedSignatureNames.Explain(signature.Verdict, signature.Reason))
                    .Add(Texts.T("Вид"), signature.IsSeal ? Texts.T("Печатка") : null)
                    .Add(Texts.T("Організація в сертифікаті"), signature.Organization)
                    .Add(Texts.T("Час підписання"), signature.SignedAt is { } moment ? ReportValues.Moment(moment) : null)
                    .Add(Texts.T("Звідки відомий час"), ImportedSignatureNames.Of(signature.TimeSource))
                    .Add(Texts.T("Сертифікат видав"), signature.Issuer)
                    .Add(Texts.T("Серійний номер"), signature.SerialNumber)
                    .Add(Texts.T("Строк дії сертифіката"), TermOf(signature.ValidFrom, signature.ValidTo))
                    .Add(Texts.T("Рівень підпису"), signature.Level)
                    .Items,
                ImportedSignatureNames.ToneOf(signature.Verdict),
                ImportedSignatureNames.TitleOf(signature.Verdict));
        }
    }
}
