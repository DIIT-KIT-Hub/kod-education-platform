using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The names of what the report counts, in the language of the reader.
/// </summary>
internal static class AppealTexts
{
    /// <summary>
    /// Names a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string Of(AppealKind kind) => kind switch
    {
        AppealKind.Proposal => Texts.In("appeal", "Пропозиція"),
        AppealKind.Statement => Texts.In("appeal", "Заява"),
        AppealKind.Complaint => Texts.In("appeal", "Скарга"),
        _ => Texts.In("appeal", "Запит на інформацію"),
    };

    /// <summary>
    /// Names a way.
    /// </summary>
    /// <param name="way">The way.</param>
    /// <returns>The name.</returns>
    public static string Of(AppealWay way) => way switch
    {
        AppealWay.InPerson => Texts.In("appeal", "Особисто"),
        AppealWay.Post => Texts.In("appeal", "Поштою"),
        AppealWay.Email => Texts.In("appeal", "Електронною поштою"),
        AppealWay.Phone => Texts.In("appeal", "Телефоном"),
        AppealWay.Electronic => Texts.In("appeal", "Через онлайн-сервіс"),
        _ => Texts.In("appeal", "Від іншого органу"),
    };

    /// <summary>
    /// Names an outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The name; that there is none yet.</returns>
    public static string Of(AppealOutcome? outcome) => outcome switch
    {
        AppealOutcome.Satisfied => Texts.In("appeal", "Задоволено"),
        AppealOutcome.Explained => Texts.In("appeal", "Надано роз'яснення"),
        AppealOutcome.Refused => Texts.In("appeal", "Відмовлено"),
        AppealOutcome.Redirected => Texts.In("appeal", "Переслано за належністю"),
        AppealOutcome.Returned => Texts.In("appeal", "Повернуто для виправлення"),
        AppealOutcome.Other => Texts.In("appeal", "Інше"),
        _ => Texts.In("appeal", "Ще без підсумку"),
    };

    /// <summary>
    /// Names what a section of the report counts by.
    /// </summary>
    /// <param name="dimension">The section.</param>
    /// <returns>The name.</returns>
    public static string Of(AppealReportDimension dimension) => dimension switch
    {
        AppealReportDimension.Total => Texts.In("appeal", "Усього"),
        AppealReportDimension.Kind => Texts.In("appeal", "Вид звернення"),
        AppealReportDimension.Topic => Texts.In("appeal", "Тема"),
        AppealReportDimension.Way => Texts.In("appeal", "Спосіб надходження"),
        AppealReportDimension.Outcome => Texts.In("appeal", "Підсумок розгляду"),
        _ => Texts.In("appeal", "Відповідальний підрозділ"),
    };
}
