namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// What an own field says of a document. The label is for people; by this the cabinet knows which value of a file belongs
/// into the field and which one to compare with a contract.
/// </summary>
public enum DocumentFieldMeaning
{
    /// <summary>The number the other side gave the document: a text.</summary>
    Number = 1,

    /// <summary>The date of the document: a day.</summary>
    Date = 2,

    /// <summary>The whole amount of the document: a number.</summary>
    Amount = 3,

    /// <summary>The currency of the amount, by its code: a text or a choice.</summary>
    Currency = 4,
}
