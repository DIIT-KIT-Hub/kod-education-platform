namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// Why an appeal is returned to its applicant. When both hold, the shorter term counts: <see cref="MissingData"/>.
/// </summary>
public enum AppealReturnReason
{
    /// <summary>It is not drawn up as the law asks: no name, address, substance, signature, date or contact for the answer (article 5).</summary>
    Improper,

    /// <summary>It is drawn up properly and lacks the data a decision needs (article 7).</summary>
    MissingData,
}
