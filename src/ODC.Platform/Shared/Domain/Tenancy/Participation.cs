namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// An account takes part in an organization it does not work in: it signs a document or talks in a chat there as a
/// guest (<see cref="Admitted"/>), or it only reads and discusses the organization's news of the whole cabinet. Kept in the master database next to the memberships, so the lists that gather a person's work from all their
/// organizations (documents waiting for their signature, chats, notifications) know which databases to read, and the
/// person's profile is copied there too. Written after the organization's change that admits the person was saved
/// (<see cref="GuestsAdmitted"/>), so a refused change grants nothing; it may still name an organization where nothing is
/// left for the person (a document deleted later) until the next start removes it (review M18): a list finds nothing
/// there meanwhile.
/// </summary>
public sealed class Participation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Participation"/> class.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="createdAt">When the person was first admitted.</param>
    /// <param name="admitted">Whether a member of the organization let the person in (else they only read its news).</param>
    public Participation(Guid userId, Guid organizationId, DateTimeOffset createdAt, bool admitted)
    {
        UserId = userId;
        OrganizationId = organizationId;
        CreatedAt = createdAt;
        Admitted = admitted;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Participation"/> class for EF Core materialization.
    /// </summary>
    private Participation()
    {
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private init; }

    /// <summary>
    /// Gets the organization.
    /// </summary>
    public Guid OrganizationId { get; private init; }

    /// <summary>
    /// Gets when the person was first admitted.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private init; }

    /// <summary>
    /// Gets a value indicating whether a member of the organization let the person in (a signer of its document, a
    /// member of its chat): only then do they get a guest's powers there. A reader who reacted to or commented on a news
    /// of the whole cabinet is known there (their profile copy is kept and their notifications are read) but gets none.
    /// </summary>
    public bool Admitted { get; private set; }

    /// <summary>
    /// Records that a member of the organization let the person in.
    /// </summary>
    public void Admit() => Admitted = true;

    /// <summary>
    /// Takes the admission away: nothing a member let the person in to is left (they still read the news there).
    /// </summary>
    public void Withdraw() => Admitted = false;
}
