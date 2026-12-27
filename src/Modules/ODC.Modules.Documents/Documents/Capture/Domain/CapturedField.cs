namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// What of a document's card a value read in its file is proposed for.
/// </summary>
public enum CapturedField
{
    /// <summary>The number the file gives the document; of a received one that is the correspondent's own.</summary>
    Number = 1,

    /// <summary>The day the file gives the document, in the form <c>yyyy-MM-dd</c>.</summary>
    Date = 2,

    /// <summary>The other side: a record of the directory, or a name that is not there.</summary>
    Counterparty = 3,

    /// <summary>A code of the other side that is not in the directory.</summary>
    CounterpartyCode = 4,

    /// <summary>The whole amount, with a point and two decimals.</summary>
    Amount = 5,

    /// <summary>The currency of the amount, by its code.</summary>
    Currency = 6,

    /// <summary>A bank account; it is only shown.</summary>
    Iban = 7,

    /// <summary>The document of the organization a letter answers.</summary>
    AnswerTo = 8,
}
