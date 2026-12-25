namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// How an incoming document arrived or an outgoing one is sent.
/// </summary>
public enum CorrespondenceWay
{
    /// <summary>
    /// By e-mail.
    /// </summary>
    Email = 0,

    /// <summary>
    /// By post.
    /// </summary>
    Post = 1,

    /// <summary>
    /// By a courier.
    /// </summary>
    Courier = 2,

    /// <summary>
    /// Handed over in person.
    /// </summary>
    InPerson = 3,

    /// <summary>
    /// Through a system of electronic exchange.
    /// </summary>
    ElectronicSystem = 4,

    /// <summary>
    /// In another way.
    /// </summary>
    Other = 5,
}
