using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Adds to the people a document waits for whoever stands in for them while they are away: both are asked.
/// </summary>
internal static class StandIns
{
    /// <summary>
    /// Whom a request is told to.
    /// </summary>
    /// <param name="participants">The participants.</param>
    /// <param name="substitutes">Who stands in for whom.</param>
    /// <returns>The participants and the substitutes of those among them who are away.</returns>
    public static IReadOnlyList<Guid> With(IReadOnlyList<Guid> participants, IReadOnlyList<DocumentSubstituteDto>? substitutes)
    {
        ArgumentNullException.ThrowIfNull(participants);
        return substitutes is not { Count: > 0 }
            ? participants
            : [.. participants.Union(substitutes.Where(s => participants.Contains(s.ParticipantId)).Select(static s => s.SubstituteId))];
    }
}
