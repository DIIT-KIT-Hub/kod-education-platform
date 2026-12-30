using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Platform.Infrastructure.Reporting;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.PrintedForms.Services;

/// <summary>
/// The verdicts on the signatures made outside the cabinet, in the words of its pages. None of them says that the cabinet
/// accepted such a signature.
/// </summary>
internal static class ImportedSignatureNames
{
    /// <summary>
    /// The verdict in a word or two.
    /// </summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>The words.</returns>
    public static string TitleOf(ImportVerdict verdict) => verdict switch
    {
        ImportVerdict.Valid => Texts.T("Дійсний"),
        ImportVerdict.ValidNoTimeProof => Texts.T("Дійсний, час не доведено"),
        ImportVerdict.Indeterminate => Texts.T("Підтверджено не все"),
        _ => Texts.T("Недійсний"),
    };

    /// <summary>
    /// The mark of a verdict.
    /// </summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>The mark.</returns>
    public static ReportTone ToneOf(ImportVerdict verdict) => verdict switch
    {
        ImportVerdict.Valid => ReportTone.Done,
        ImportVerdict.ValidNoTimeProof => ReportTone.Neutral,
        ImportVerdict.Indeterminate => ReportTone.Warning,
        _ => ReportTone.Refused,
    };

    /// <summary>
    /// What a verdict means: its reason, else the verdict in a sentence.
    /// </summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="reason">Its reason.</param>
    /// <returns>The sentence.</returns>
    public static string Explain(ImportVerdict verdict, ImportReason reason) => reason switch
    {
        ImportReason.NotInForce => Texts.T("Сертифікат не чинний, і ніщо не доводить, що підпис зроблено, поки він діяв."),
        ImportReason.UnknownIssuer => Texts.T("Видавця сертифіката немає в чинному Довірчому списку."),
        ImportReason.Revoked => Texts.T("Сертифікат відкликано. Чи був він відкликаний, коли підписували, кабінет не знає."),
        ImportReason.StatusUnknown => Texts.T("Надавач не повідомив, чи не відкликано сертифікат."),
        ImportReason.NotConfirmed => Texts.T("Сервер не зміг перевірити сам підпис: його створено за старим алгоритмом або сертифікат видав невідомий надавач."),
        ImportReason.NotQualified => Texts.T("Сертифікат не є кваліфікованим."),
        ImportReason.NotForSigning => Texts.T("Сертифікат видано не для підписів і печаток."),
        ImportReason.ChangedLater => Texts.T("Файл змінено після цього підпису. Підпис стосується лише попередньої версії файлу."),
        ImportReason.DoesNotMatch => Texts.T("Підпис не відповідає файлу або ключу сертифіката."),
        _ => verdict switch
        {
            ImportVerdict.Valid => Texts.T("Підпис відповідає файлу. Позначка часу доводить, що сертифікат тоді був чинний."),
            ImportVerdict.ValidNoTimeProof => Texts.T("Підпис відповідає файлу, а сертифікат був чинний під час перевірки. Коли саме підписано, ніщо не доводить."),
            ImportVerdict.Indeterminate => Texts.T("Кабінет не може остаточно сказати, чи дійсний цей підпис."),
            _ => Texts.T("Підпис не відповідає файлу або сертифікату."),
        },
    };

    /// <summary>
    /// What tells the time of such a signature.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The words.</returns>
    public static string Of(ImportTimeSource source) => source switch
    {
        ImportTimeSource.TimeStamp => Texts.T("Позначка часу, перевірена сервером"),
        ImportTimeSource.SignatureAttribute => Texts.T("Час, який записала програма підписанта. Доказом він не є"),
        _ => Texts.T("У файлі немає часу підписання"),
    };
}
