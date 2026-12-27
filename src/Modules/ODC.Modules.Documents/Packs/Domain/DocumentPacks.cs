namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// The packs the cabinet offers. They are sensible starting points, not state forms: a text of them never says otherwise.
/// </summary>
public static class DocumentPacks
{
    /// <summary>
    /// The packs as they are installed on a day.
    /// </summary>
    /// <param name="today">The Kyiv day: the school years offered are counted from it.</param>
    /// <returns>The packs in the order of the page.</returns>
    public static IReadOnlyList<DocumentPack> On(DateOnly today) => [HrPack.Define(), EducationPack.Define(today), AccountingPack.Define()];

    /// <summary>
    /// Finds a pack as it is installed on a day.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The pack, or <see langword="null"/>.</returns>
    public static DocumentPack? Find(string id, DateOnly today) => On(today).FirstOrDefault(p => p.Id == id);
}
