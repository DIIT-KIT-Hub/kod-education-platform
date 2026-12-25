using System.Text;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The note beside an evidence record in the archive package, in both languages whatever the reader's is: it outlives the
/// cabinet.
/// </summary>
internal static class EvidenceReadme
{
    /// <summary>
    /// The text.
    /// </summary>
    private const string Content = """
        СВІДЧЕННЯ ЗБЕРЕЖЕННЯ

        record.ers - запис свідчень за RFC 4998 (EvidenceRecord, DER). Він доводить, що файли справи існували в цьому
        самому вигляді на час позначок часу, які він містить.
        objects.json - перелік файлів, які охоплює запис, з їхніми SHA-256. Сам objects.json теж охоплений записом.

        Як перевірити:
        1. Для кожного файлу з objects.json знайдіть у пакеті файл із тим самим SHA-256 (manifest.json містить SHA-256
           усіх файлів пакета).
        2. Передайте ці файли разом з objects.json як одну групу об'єктів даних програмі, що перевіряє записи свідчень
           за RFC 4998, а record.ers - як запис.
        3. Перевірте за Довірчим списком, що позначки часу видав кваліфікований надавач.

        Запис не продовжує строк дії підписів і не робить недійсний підпис дійсним. Він доводить лише існування та
        незмінність файлів.

        EVIDENCE OF PRESERVATION

        record.ers is an evidence record by RFC 4998 (EvidenceRecord, DER). It proves that the files of the case existed,
        exactly as they are, at the times of the time-stamps it holds.
        objects.json lists the files the record covers with their SHA-256. The record covers objects.json too.

        How to verify:
        1. For every file of objects.json find the file of the package with the same SHA-256 (manifest.json holds the
           SHA-256 of every file of the package).
        2. Give these files together with objects.json, as one group of data objects, to a program that verifies
           RFC 4998 evidence records, and record.ers as the record.
        3. Check in the trust list that a qualified provider issued the time-stamps.

        The record does not extend the validity of the signatures, nor does it make an invalid signature valid. It proves
        only that the files existed and did not change.

        """;

    /// <summary>
    /// The file.
    /// </summary>
    /// <returns>The text in UTF-8.</returns>
    public static byte[] Write() => Encoding.UTF8.GetBytes(Content);
}
