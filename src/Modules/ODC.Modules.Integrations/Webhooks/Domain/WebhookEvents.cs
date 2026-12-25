namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// The public names of the events a webhook tells of. They are a contract with other systems: a name is never changed, only
/// added.
/// </summary>
public static class WebhookEvents
{
    /// <summary>A document was sent for signing.</summary>
    public const string Submitted = "document.submitted";

    /// <summary>A signer signed a document.</summary>
    public const string Signed = "document.signed";

    /// <summary>A document got every signature of its route.</summary>
    public const string Completed = "document.completed";

    /// <summary>
    /// A participant approved the document.
    /// </summary>
    public const string Approved = "document.approved";

    /// <summary>
    /// A participant confirmed that they have read the document.
    /// </summary>
    public const string Acknowledged = "document.acknowledged";

    /// <summary>
    /// The electronic seal of the organization was put on a document.
    /// </summary>
    public const string Sealed = "document.sealed";

    /// <summary>A signer declined a document.</summary>
    public const string Refused = "document.refused";

    /// <summary>The author withdrew a document from signing.</summary>
    public const string Withdrawn = "document.withdrawn";

    /// <summary>
    /// Everybody a round of acquaintance named has acknowledged the document.
    /// </summary>
    public const string AcquaintanceCompleted = "document.acquaintance-completed";

    /// <summary>A journal took a document: its number is the registration index.</summary>
    public const string Registered = "document.registered";

    /// <summary>The parties of a completed document agreed to annul it.</summary>
    public const string Annulled = "document.annulled";

    /// <summary>A test asked for by a person; no subscription names it.</summary>
    public const string Ping = "ping";

    /// <summary>
    /// Gets the events a subscription chooses from.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [Submitted, Signed, Approved, Acknowledged, Completed, Refused, Withdrawn, AcquaintanceCompleted, Registered, Sealed, Annulled];
}
