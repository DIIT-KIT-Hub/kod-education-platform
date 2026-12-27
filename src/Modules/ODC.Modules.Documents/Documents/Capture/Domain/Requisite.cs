namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// What a document of a type usually has to name.
/// </summary>
public enum Requisite
{
    /// <summary>The name of the document.</summary>
    Title = 1,

    /// <summary>The number.</summary>
    Number = 2,

    /// <summary>The date.</summary>
    Date = 3,

    /// <summary>The name of the enterprise it is drawn up for.</summary>
    Company = 4,

    /// <summary>Both sides.</summary>
    BothParties = 5,

    /// <summary>The supplier.</summary>
    Supplier = 6,

    /// <summary>The bank account.</summary>
    Iban = 7,

    /// <summary>The amount.</summary>
    Amount = 8,

    /// <summary>The amount or the quantity.</summary>
    AmountOrQuantity = 9,

    /// <summary>What was done or delivered; the cabinet does not look for it.</summary>
    Operation = 10,

    /// <summary>For how long it is in force.</summary>
    Term = 11,

    /// <summary>The heading that says what it is about.</summary>
    Heading = 12,

    /// <summary>To whom it is written.</summary>
    Addressee = 13,

    /// <summary>The position of the person who signs.</summary>
    SignerPosition = 14,

    /// <summary>The name of the person who signs.</summary>
    SignerName = 15,
}
