namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Asks every module (<see cref="IParticipationEvidence"/>) what it still holds of people in an organization.
/// </summary>
internal static class ParticipationEvidence
{
    /// <summary>
    /// Finds which of the people any module still holds something of; a person is let in when any module says so.
    /// Without any module that answers (a host without the modules) everyone counts as found and let in, so nothing is
    /// removed or taken away on a guess.
    /// </summary>
    /// <param name="services">The services of a scope of the organization.</param>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people found, each with whether they were let in.</returns>
    public static async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IServiceProvider services, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var sources = services.GetServices<IParticipationEvidence>().ToList();
        if (sources.Count == 0)
        {
            return people.Distinct().ToDictionary(static id => id, static _ => true);
        }

        var found = new Dictionary<Guid, bool>();
        foreach (var source in sources)
        {
            foreach (var (id, admitted) in await source.FindAsync(people, cancellationToken))
            {
                found[id] = admitted || found.GetValueOrDefault(id);
            }
        }

        return found;
    }
}
