namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// Why a value is proposed. The client puts the reasons into words.
/// </summary>
public enum CaptureReason
{
    /// <summary>It stands beside the name of the document.</summary>
    NextToTitle = 1,

    /// <summary>It stands beside the word that names it.</summary>
    NextToLabel = 2,

    /// <summary>A number with a date on its line.</summary>
    NextToDate = 3,

    /// <summary>A date on the line of the number.</summary>
    OnLineOfNumber = 4,

    /// <summary>It stands among the first lines.</summary>
    AtTop = 5,

    /// <summary>Its check digit is right.</summary>
    CheckDigit = 6,

    /// <summary>The directory of counterparties has it.</summary>
    InDirectory = 7,

    /// <summary>The directory has a similar name.</summary>
    SimilarName = 8,

    /// <summary>The side is named by its role: a supplier, a buyer.</summary>
    NextToRole = 9,

    /// <summary>It stands beside the word for the whole amount.</summary>
    NextToTotal = 10,

    /// <summary>The amount without the tax and the tax make it up.</summary>
    SumsUp = 11,

    /// <summary>The amount in words is the same.</summary>
    MatchesWords = 12,

    /// <summary>The amount in words is another one; which of them is right the cabinet does not know.</summary>
    DiffersFromWords = 13,

    /// <summary>Several values fit equally.</summary>
    SeveralFound = 14,

    /// <summary>A document of the organization has this index and this day.</summary>
    InRegister = 15,

    /// <summary>The text was recognized from a picture and may hold mistakes.</summary>
    Recognized = 16,

    /// <summary>A name after the legal form of a company or of an entrepreneur.</summary>
    AfterLegalForm = 17,
}
