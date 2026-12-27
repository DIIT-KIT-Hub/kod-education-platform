namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// What the comparison of the documents of a contract with its amount came to.
/// </summary>
public enum ContractAmountOutcome
{
    /// <summary>The documents the reader sees come to no more than the contract.</summary>
    Within = 1,

    /// <summary>They come to more.</summary>
    Exceeds = 2,

    /// <summary>The contract has no amount, or the reader does not see its terms: the answer does not tell which.</summary>
    TermsUnavailable = 3,

    /// <summary>The document has no amount in a field that means one.</summary>
    NoAmount = 4,

    /// <summary>A document names no currency.</summary>
    CurrencyUnknown = 5,

    /// <summary>The currencies differ.</summary>
    CurrencyDiffers = 6,

    /// <summary>They come to more than a contract whose amount is without the tax: the tax may be the difference.</summary>
    TaxUnknown = 7,
}
