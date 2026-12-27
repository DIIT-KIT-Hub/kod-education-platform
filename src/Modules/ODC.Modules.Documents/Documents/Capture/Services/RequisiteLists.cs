using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The requisites looked for in a document of each type, all in one place. Sources: for acts, delivery notes and invoices
/// part 2 of article 9 of the Law of Ukraine "On Accounting and Financial Reporting in Ukraine"; for orders, directives and
/// letters the layout of DSTU 4163:2020; for contracts article 638 of the Civil Code (the essential terms). As of
/// 2026-12-26, to be reviewed by an accountant and a lawyer: until then, and after, they only advise.
/// </summary>
internal static class RequisiteLists
{
    /// <summary>
    /// The code of the invoice of the accounting pack.
    /// </summary>
    public const string Invoice = "accounting-invoice";

    /// <summary>
    /// The code of the delivery note of the accounting pack.
    /// </summary>
    public const string DeliveryNote = "accounting-delivery-note";

    /// <summary>
    /// What a primary accounting document has.
    /// </summary>
    private static readonly Requisite[] Primary =
        [Requisite.Title, Requisite.Date, Requisite.Company, Requisite.Operation, Requisite.AmountOrQuantity, Requisite.SignerPosition, Requisite.SignerName];

    /// <summary>
    /// What an administrative document has.
    /// </summary>
    private static readonly Requisite[] Administrative =
        [Requisite.Title, Requisite.Date, Requisite.Number, Requisite.Heading, Requisite.SignerPosition, Requisite.SignerName];

    /// <summary>
    /// The lists by the code of the type.
    /// </summary>
    private static readonly Dictionary<string, Requisite[]> Lists = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Act"] = Primary,
        [DeliveryNote] = Primary,
        [Invoice] = [Requisite.Number, Requisite.Date, Requisite.Supplier, Requisite.Iban, Requisite.Amount],
        ["Contract"] = [Requisite.Number, Requisite.Date, Requisite.BothParties, Requisite.Amount, Requisite.Term],
        ["Order"] = Administrative,
        ["Directive"] = Administrative,
        ["Letter"] = [Requisite.Date, Requisite.Number, Requisite.Addressee, Requisite.SignerPosition, Requisite.SignerName],
    };

    /// <summary>
    /// Whether a type is the invoice: its amounts are not added to those of acts.
    /// </summary>
    /// <param name="code">The code of the type.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsInvoice(string code) => string.Equals(code, Invoice, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The requisites of a type.
    /// </summary>
    /// <param name="code">The code of the type.</param>
    /// <returns>The requisites; none for a type without a list.</returns>
    public static IReadOnlyList<Requisite> Of(string code) => Lists.GetValueOrDefault(code, []);
}
