namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What a module still holds of people in an organization they take part in without working there (a document route, a
/// chat, a notification), resolved in a scope of that organization. The start asks every module and removes the
/// participations nothing is left of, and takes the admission from a person who is only known there any more
/// (<see cref="Memberships.SettleParticipationsAsync"/>, review M18).
/// </summary>
public interface IParticipationEvidence
{
    /// <summary>
    /// Finds which of the people the module still holds something of in this organization.
    /// </summary>
    /// <param name="people">The people who take part in the organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people found, each with whether a member of the organization let them in (a signer, a chat member)
    /// or they are only known there (a recipient of its notifications).</returns>
    Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken);
}
