namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// A term of a contract, as the record of its changes names it.
/// </summary>
public enum ContractField
{
    /// <summary>The number the parties gave it.</summary>
    Number = 0,

    /// <summary>The day it was concluded.</summary>
    SignedOn = 1,

    /// <summary>The subject.</summary>
    Subject = 2,

    /// <summary>The amount.</summary>
    Amount = 3,

    /// <summary>The currency.</summary>
    Currency = 4,

    /// <summary>Whether the amount includes VAT.</summary>
    Vat = 5,

    /// <summary>The first day.</summary>
    StartsOn = 6,

    /// <summary>The last day.</summary>
    EndsOn = 7,

    /// <summary>What becomes of it after the last day.</summary>
    Prolongation = 8,

    /// <summary>The period of the prolongation in months.</summary>
    ProlongationMonths = 9,

    /// <summary>How many days before the end a refusal of the prolongation is told.</summary>
    NoticeDays = 10,

    /// <summary>The responsible person (an identifier).</summary>
    Responsible = 11,

    /// <summary>The responsible unit (an identifier).</summary>
    Unit = 12,

    /// <summary>The notes (never their text).</summary>
    Notes = 13,

    /// <summary>The note on the disagreements (never its text).</summary>
    DisagreementNote = 14,
}
