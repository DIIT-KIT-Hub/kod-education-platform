namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The built-in types of documents (the common set of Ukrainian office work, DSTU 4163). The migration writes them, so
/// every organization has the same rows with the same keys; never change a key or a code.
/// </summary>
public static class BuiltInDocumentTypes
{
    /// <summary>
    /// Gets the key of the order (наказ).
    /// </summary>
    public static Guid Order { get; } = new("d0c70000-0000-7000-8000-000000000001");

    /// <summary>
    /// Gets the key of the directive (розпорядження).
    /// </summary>
    public static Guid Directive { get; } = new("d0c70000-0000-7000-8000-000000000002");

    /// <summary>
    /// Gets the key of the internal memo (службова записка).
    /// </summary>
    public static Guid Memo { get; } = new("d0c70000-0000-7000-8000-000000000003");

    /// <summary>
    /// Gets the key of the application (заява).
    /// </summary>
    public static Guid Application { get; } = new("d0c70000-0000-7000-8000-000000000004");

    /// <summary>
    /// Gets the key of the report (звіт).
    /// </summary>
    public static Guid Report { get; } = new("d0c70000-0000-7000-8000-000000000005");

    /// <summary>
    /// Gets the key of the minutes of a meeting (протокол).
    /// </summary>
    public static Guid Minutes { get; } = new("d0c70000-0000-7000-8000-000000000006");

    /// <summary>
    /// Gets the key of the contract (договір).
    /// </summary>
    public static Guid Contract { get; } = new("d0c70000-0000-7000-8000-000000000007");

    /// <summary>
    /// Gets the key of the certificate (довідка).
    /// </summary>
    public static Guid Certificate { get; } = new("d0c70000-0000-7000-8000-000000000008");

    /// <summary>
    /// Gets the key of the regulation, statute or instruction (положення, інструкція).
    /// </summary>
    public static Guid Regulation { get; } = new("d0c70000-0000-7000-8000-000000000009");

    /// <summary>
    /// Gets the key of the letter (лист).
    /// </summary>
    public static Guid Letter { get; } = new("d0c70000-0000-7000-8000-00000000000a");

    /// <summary>
    /// Gets the key of the act (акт): acceptance, inspection, write-off.
    /// </summary>
    public static Guid Act { get; } = new("d0c70000-0000-7000-8000-00000000000b");

    /// <summary>
    /// Gets the key of any other document.
    /// </summary>
    public static Guid Other { get; } = new("d0c70000-0000-7000-8000-000000000063");

    /// <summary>
    /// Gets the rows of the built-in types.
    /// </summary>
    public static IReadOnlyList<DocumentType> All { get; } =
    [
        new(Order, "Order", "Наказ", 10),
        new(Directive, "Directive", "Розпорядження", 20),
        new(Memo, "Memo", "Службова записка", 30),
        new(Application, "Application", "Заява", 40),
        new(Report, "Report", "Звіт", 50),
        new(Minutes, "Minutes", "Протокол", 60),
        new(Contract, "Contract", "Договір", 70, isContract: true),
        new(Certificate, "Certificate", "Довідка", 80),
        new(Regulation, "Regulation", "Положення / інструкція", 90),
        new(Letter, "Letter", "Лист", 100),
        new(Act, "Act", "Акт", 110),
        new(Other, "Other", "Інший документ", 990),
    ];
}
