using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Names the data an export or an import works with, as its page does.
/// </summary>
internal static class JobSubject
{
    /// <summary>
    /// The name of a kind of jobs in the current language.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string Of(string kind) => kind switch
    {
        "documents.register" => Texts.T("Документи"),
        "documents.journal" => Texts.T("Журнал реєстрації"),
        "documents.resolutions" => Texts.T("Доручення"),
        "documents.seals" => Texts.T("Журнал печатки"),
        "documents.contracts" => Texts.T("Договори"),
        "documents.counterparties" => Texts.T("Контрагенти"),
        "documents.acquaintance" => Texts.T("Лист ознайомлення"),
        "documents.deal-timeline" => Texts.T("Хронологія угоди"),
        "documents.appeals" => Texts.T("Звіт про звернення громадян"),
        "people.users" => Texts.T("Користувачі"),
        _ => Texts.T("Дані кабінету"),
    };
}
