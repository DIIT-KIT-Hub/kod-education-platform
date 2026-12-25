using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The registration journals of the appeals, one per kind. The migration writes them once; no list of journals of documents
/// shows them (<see cref="RegistrationJournal.IsForAppeals"/>). Never change a key or a code.
/// </summary>
public static class BuiltInAppealJournals
{
    /// <summary>
    /// Gets the rows of the journals.
    /// </summary>
    public static IReadOnlyList<RegistrationJournal> All { get; } =
    [
        new(Of(AppealKind.Proposal), "AP-PRO", "Пропозиції громадян", DocumentFlow.Incoming, "ПР-{yyyy}/{n}", 110, isForAppeals: true),
        new(Of(AppealKind.Statement), "AP-STM", "Заяви громадян", DocumentFlow.Incoming, "ЗА-{yyyy}/{n}", 120, isForAppeals: true),
        new(Of(AppealKind.Complaint), "AP-CMP", "Скарги громадян", DocumentFlow.Incoming, "СК-{yyyy}/{n}", 130, isForAppeals: true),
        new(Of(AppealKind.InformationRequest), "AP-INF", "Запити на публічну інформацію", DocumentFlow.Incoming, "ЗІ-{yyyy}/{n}", 140, isForAppeals: true),
    ];

    /// <summary>
    /// The key of the journal of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The key.</returns>
    public static Guid Of(AppealKind kind) => kind switch
    {
        AppealKind.Proposal => new Guid("d0c70001-0000-7000-8000-000000000004"),
        AppealKind.Statement => new Guid("d0c70001-0000-7000-8000-000000000005"),
        AppealKind.Complaint => new Guid("d0c70001-0000-7000-8000-000000000006"),
        AppealKind.InformationRequest => new Guid("d0c70001-0000-7000-8000-000000000007"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
