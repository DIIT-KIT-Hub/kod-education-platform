using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// The pack of the accounting department: the papers of a supplier that are not among the built-in types (an act of services
/// is the built-in "Act"). Their fields say what they mean, so the values of a file can be proposed for them and the amount
/// compared with a contract.
/// </summary>
internal static class AccountingPack
{
    /// <summary>
    /// Defines the pack.
    /// </summary>
    /// <returns>The pack.</returns>
    public static DocumentPack Define() => new(
        "accounting",
        1,
        "Бухгалтерські документи",
        "Рахунки на оплату й видаткові накладні постачальників: номер, дата, сума й валюта окремими полями.",
        700,
        [
            new(
                "accounting-invoice",
                "Рахунок на оплату",
                "Рахунок постачальника: що оплатити, скільки й до якого дня.",
                NumberSuffix: null,
                TakesRoute: true,
                [.. Facts("invoice", "Номер рахунка", "Дата рахунка"), PackFields.Date("due_date", "Сплатити до")],
                [
                    new TypeSign("рахунок на оплату", TypeSignPlace.Title, 3),
                    new TypeSign("рахунок-фактура", TypeSignPlace.Title, 3),
                    new TypeSign("рахунок №", TypeSignPlace.Title, 2),
                    new TypeSign("постачальник", TypeSignPlace.Anywhere, 1),
                    new TypeSign("до сплати", TypeSignPlace.Anywhere, 1),
                    new TypeSign("платник", TypeSignPlace.Anywhere, 1),
                ]),
            new(
                "accounting-delivery-note",
                "Видаткова накладна",
                "Передача товару від постачальника: що, скільки й на яку суму.",
                NumberSuffix: null,
                TakesRoute: false,
                Facts("note", "Номер накладної", "Дата накладної"),
                [
                    new TypeSign("видаткова накладна", TypeSignPlace.Title, 3),
                    new TypeSign("накладна №", TypeSignPlace.Title, 2),
                    new TypeSign("відвантажив", TypeSignPlace.Anywhere, 1),
                    new TypeSign("отримав", TypeSignPlace.Anywhere, 1),
                    new TypeSign("податкова накладна", TypeSignPlace.Title, -3),
                ]),
        ],
        new DocumentPackRoute(
            "Оплата рахунка",
            [
                new DocumentPackStep(SystemRoles.DeputyHead, "Заступник керівника", ParticipantRole.Approve),
                new DocumentPackStep(SystemRoles.Head, "Керівник організації", ParticipantRole.Sign),
            ]));

    /// <summary>
    /// The fields both papers have: the supplier's own number and day, the whole amount and its currency.
    /// </summary>
    /// <param name="prefix">What the keys begin with.</param>
    /// <param name="number">The label of the number.</param>
    /// <param name="date">The label of the day.</param>
    /// <returns>The fields.</returns>
    private static DocumentFieldDefinition[] Facts(string prefix, string number, string date) =>
    [
        PackFields.Text($"{prefix}_number", number) with { Meaning = DocumentFieldMeaning.Number },
        PackFields.Date($"{prefix}_date", date) with { Meaning = DocumentFieldMeaning.Date },
        PackFields.Number("amount", "Сума, разом") with { Meaning = DocumentFieldMeaning.Amount },
        PackFields.Choice("currency", "Валюта", "UAH", "USD", "EUR") with { Meaning = DocumentFieldMeaning.Currency },
    ];
}
