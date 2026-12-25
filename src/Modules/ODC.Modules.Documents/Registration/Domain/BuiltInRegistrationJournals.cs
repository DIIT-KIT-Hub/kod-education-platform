namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// The journals every organization begins with. The migration writes them once; what an organization sets on them lives in
/// the same rows, so no later migration writes them again. Never change a key or a code.
/// </summary>
public static class BuiltInRegistrationJournals
{
    /// <summary>
    /// Gets the key of the journal of incoming documents.
    /// </summary>
    public static Guid Incoming { get; } = new("d0c70001-0000-7000-8000-000000000001");

    /// <summary>
    /// Gets the key of the journal of outgoing documents.
    /// </summary>
    public static Guid Outgoing { get; } = new("d0c70001-0000-7000-8000-000000000002");

    /// <summary>
    /// Gets the key of the journal of internal documents.
    /// </summary>
    public static Guid Internal { get; } = new("d0c70001-0000-7000-8000-000000000003");

    /// <summary>
    /// Gets the rows of the built-in journals.
    /// </summary>
    public static IReadOnlyList<RegistrationJournal> All { get; } =
    [
        new(Incoming, "IN", "Вхідні документи", DocumentFlow.Incoming, "ВХ-{yyyy}/{n}", 10),
        new(Outgoing, "OUT", "Вихідні документи", DocumentFlow.Outgoing, "ВИХ-{yyyy}/{n}", 20),
        new(Internal, "INT", "Внутрішні документи", DocumentFlow.Internal, "ВН-{yyyy}/{n}", 30),
    ];
}
