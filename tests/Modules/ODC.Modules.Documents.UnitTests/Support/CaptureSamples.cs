namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The texts the rules of the reading are tried on.
/// </summary>
internal static class CaptureSamples
{
    /// <summary>
    /// The code of the supplier of <see cref="Act"/>.
    /// </summary>
    public const string Supplier = "14360570";

    /// <summary>
    /// The code of the customer of <see cref="Act"/>.
    /// </summary>
    public const string Customer = "37193071";

    /// <summary>
    /// An act with everything an act has: its own number and day beside those of the contract.
    /// </summary>
    public const string Act = """
        АКТ НАДАННЯ ПОСЛУГ № 15
        від 19 жовтня 2026 р.
        до договору № 7 від 01.02.2026
        Виконавець: ТОВ «Промінь», код ЄДРПОУ 14360570, IBAN UA22 3052 9900 0002 6001 2345 67890
        Замовник: ТОВ «Наші», код ЄДРПОУ 37193071
        Всього без ПДВ: 1 000,00 грн
        ПДВ 20%: 200,00 грн
        Всього з ПДВ: 1 200,00 грн
        Одна тисяча двісті гривень 00 копійок
        Директор  І. Петренко
        """;
}
