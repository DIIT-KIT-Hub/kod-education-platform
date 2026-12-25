namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// What a route asks of one of its participants.
/// </summary>
public enum ParticipantRole
{
    /// <summary>Signs the document with their key.</summary>
    Sign = 0,

    /// <summary>Agrees with the document, or declines it, without a signature.</summary>
    Approve = 1,

    /// <summary>Confirms that they have read the document.</summary>
    Acknowledge = 2,

    /// <summary>Is told of the document once their stage opens; nothing is asked of them.</summary>
    Inform = 3,

    /// <summary>Puts the electronic seal of the document's organization on it, with the organization's key.</summary>
    Seal = 4,
}
