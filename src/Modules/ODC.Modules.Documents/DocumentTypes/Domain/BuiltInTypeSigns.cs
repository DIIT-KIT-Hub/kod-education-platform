namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The signs of the built-in types, used while an organization has not written its own. A line that holds nothing but the
/// name of a type counts by itself, so a type without any sign is recognized by its name.
/// </summary>
public static class BuiltInTypeSigns
{
    /// <summary>
    /// The signs by the type.
    /// </summary>
    private static readonly Dictionary<Guid, IReadOnlyList<TypeSign>> Signs = new()
    {
        [BuiltInDocumentTypes.Order] =
        [
            new("наказ", TypeSignPlace.Title, 3),
            new("наказую", TypeSignPlace.Anywhere, 2),
            new("з основної діяльності", TypeSignPlace.Anywhere, 1),
            new("на виконання наказу", TypeSignPlace.Anywhere, -2),
        ],
        [BuiltInDocumentTypes.Directive] =
        [
            new("розпорядження", TypeSignPlace.Title, 3),
            new("зобов'язую", TypeSignPlace.Anywhere, 2),
        ],
        [BuiltInDocumentTypes.Memo] =
        [
            new("службова записка", TypeSignPlace.Title, 3),
            new("доповідна записка", TypeSignPlace.Title, 3),
            new("пояснювальна записка", TypeSignPlace.Title, 3),
            new("доводжу до вашого відома", TypeSignPlace.Anywhere, 2),
            new("прошу", TypeSignPlace.Anywhere, 1),
        ],
        [BuiltInDocumentTypes.Application] =
        [
            new("заява", TypeSignPlace.Title, 3),
            new("прошу надати", TypeSignPlace.Anywhere, 1),
            new("прошу звільнити", TypeSignPlace.Anywhere, 2),
            new("прошу прийняти", TypeSignPlace.Anywhere, 2),
            new("заява про приєднання", TypeSignPlace.Anywhere, -3),
        ],
        [BuiltInDocumentTypes.Report] =
        [
            new("звіт", TypeSignPlace.Title, 3),
            new("звітний період", TypeSignPlace.Anywhere, 2),
            new("за період", TypeSignPlace.Anywhere, 1),
        ],
        [BuiltInDocumentTypes.Minutes] =
        [
            new("протокол", TypeSignPlace.Title, 3),
            new("порядок денний", TypeSignPlace.Anywhere, 2),
            new("слухали", TypeSignPlace.Anywhere, 2),
            new("ухвалили", TypeSignPlace.Anywhere, 2),
            new("присутні", TypeSignPlace.Anywhere, 1),
            new("протокол розбіжностей", TypeSignPlace.Title, -3),
        ],
        [BuiltInDocumentTypes.Contract] =
        [
            new("договір", TypeSignPlace.Title, 3),
            new("контракт", TypeSignPlace.Title, 3),
            new("предмет договору", TypeSignPlace.Anywhere, 2),
            new("реквізити сторін", TypeSignPlace.Anywhere, 2),
            new("з однієї сторони", TypeSignPlace.Anywhere, 1),
            new("додаткова угода", TypeSignPlace.Title, -3),
            new("акт", TypeSignPlace.Title, -3),
            new("рахунок", TypeSignPlace.Title, -3),
            new("накладна", TypeSignPlace.Title, -3),
        ],
        [BuiltInDocumentTypes.Certificate] =
        [
            new("довідка", TypeSignPlace.Title, 3),
            new("за місцем вимоги", TypeSignPlace.Anywhere, 2),
            new("видана", TypeSignPlace.Anywhere, 1),
        ],
        [BuiltInDocumentTypes.Regulation] =
        [
            new("положення", TypeSignPlace.Title, 3),
            new("інструкція", TypeSignPlace.Title, 3),
            new("загальні положення", TypeSignPlace.Anywhere, 2),
            new("затверджено", TypeSignPlace.Anywhere, 1),
        ],
        [BuiltInDocumentTypes.Letter] =
        [
            new("на №", TypeSignPlace.Anywhere, 1),
            new("шановний", TypeSignPlace.Anywhere, 2),
            new("шановна", TypeSignPlace.Anywhere, 2),
            new("шановні", TypeSignPlace.Anywhere, 2),
            new("з повагою", TypeSignPlace.Anywhere, 2),
            new("наказ", TypeSignPlace.Title, -3),
            new("договір", TypeSignPlace.Title, -3),
            new("акт", TypeSignPlace.Title, -3),
            new("рахунок", TypeSignPlace.Title, -3),
            new("заява", TypeSignPlace.Title, -3),
            new("протокол", TypeSignPlace.Title, -3),
        ],
        [BuiltInDocumentTypes.Act] =
        [
            new("акт", TypeSignPlace.Title, 3),
            new("наданих послуг", TypeSignPlace.Anywhere, 2),
            new("виконаних робіт", TypeSignPlace.Anywhere, 2),
            new("приймання-передачі", TypeSignPlace.Anywhere, 2),
        ],
    };

    /// <summary>
    /// The signs the cabinet brings for a type.
    /// </summary>
    /// <param name="typeId">The type.</param>
    /// <returns>The signs; none for an own type and for "Other".</returns>
    public static IReadOnlyList<TypeSign> Of(Guid typeId) => Signs.GetValueOrDefault(typeId, []);
}
