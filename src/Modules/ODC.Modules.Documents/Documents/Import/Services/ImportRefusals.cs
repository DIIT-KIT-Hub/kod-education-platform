using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// The refusals of the import. The codes of the verifier stay, but its messages ask a signer to sign again, while whoever
/// imports a file did not sign it: they are told what is wrong with the file.
/// </summary>
internal static class ImportRefusals
{
    /// <summary>
    /// The error code of a file that already became a document of the organization.
    /// </summary>
    public const string DuplicateCode = "document_already_imported";

    /// <summary>
    /// The error code of a container with more files than a document may have annexes.
    /// </summary>
    public const string TooManyFilesCode = "import_too_many_files";

    /// <summary>
    /// The error code of a file over the limit of a document.
    /// </summary>
    public const string TooLargeCode = "import_file_too_large";

    /// <summary>
    /// The error code of a file none of whose signatures the server could confirm.
    /// </summary>
    public const string UnconfirmedCode = "import_unconfirmed";

    /// <summary>
    /// The refusal of a file imported before. It does not tell which document it became: whoever imports may not see it.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Duplicate() => Error.Conflict(Texts.T("Цей файл уже імпортовано в організації."), DuplicateCode);

    /// <summary>
    /// The refusal of a file that got no turn in the lane.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new(DocumentImportLane.ImportBusyCode, Texts.T("Сервер зараз перевіряє багато файлів. Спробуйте ще раз за хвилину."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// The refusal of a file over the limit.
    /// </summary>
    /// <param name="megabytes">The limit in megabytes.</param>
    /// <returns>The error.</returns>
    public static Error TooLarge(long megabytes) => Error.Validation(Texts.T("Файл завеликий: дозволено до {0} МБ.", megabytes), TooLargeCode);

    /// <summary>
    /// Tells a refusal of the verifier to whoever imports the file.
    /// </summary>
    /// <param name="error">The refusal.</param>
    /// <returns>The same with a message about the file.</returns>
    public static Error Explain(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var message = error.Code switch
        {
            "signature_unreadable" => Texts.T("Файл із підписом пошкоджений, надто складний або не є файлом підпису."),
            "signature_document_mismatch" => Texts.T("Підпис зроблено для іншого файлу. Перевірте, чи правильно вибрано оригінал."),
            "signature_invalid" => Texts.T("Підпис не відповідає файлу: файл змінено після підписання або пошкоджено."),
            "signature_container" => Texts.T("У контейнері є зайві файли, або його побудовано не за правилами ASiC."),
            "signature_timestamp" => Texts.T("Позначка часу у файлі пошкоджена."),
            "signature_pdf_changed" or "signature_coverage" => Texts.T("PDF-файл змінено після підписання так, що підписи більше не охоплюють його вмісту."),
            "certificate_untrusted" => Texts.T("У підписі є сертифікат центру, якого немає в переліку довіри, тому кабінет не може його перевірити."),
            "signature_unverifiable" => Texts.T("Сервер зараз не може перевірити підписи цього виду. Спробуйте пізніше або зверніться до адміністратора."),
            _ => error.Message,
        };
        return error with { Message = message };
    }

    /// <summary>
    /// The refusal of a file without a single signature the server confirmed.
    /// </summary>
    /// <param name="isBroken">Whether some signature does not match the file.</param>
    /// <returns>The error.</returns>
    public static Error Unconfirmed(bool isBroken)
        => isBroken
            ? Explain(new Error("signature_invalid", string.Empty, ErrorType.Validation))
            : Error.Validation(Texts.T("Жодного підпису не вдалося підтвердити: їхні сертифікати вже не чинні або невідомі, а позначки часу, яка б довела час підписання, немає."), UnconfirmedCode);
}
