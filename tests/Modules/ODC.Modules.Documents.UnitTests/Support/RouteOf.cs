using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The routes the tests write out.
/// </summary>
internal static class RouteOf
{
    /// <summary>
    /// Signers one after another: a stage each.
    /// </summary>
    /// <param name="signers">The signers.</param>
    /// <returns>The stages.</returns>
    internal static IReadOnlyList<RouteStage> Sequence(params Guid[] signers) => [.. signers.Select(static id => Stage((id, ParticipantRole.Sign)))];

    /// <summary>
    /// Signers all at once: one stage.
    /// </summary>
    /// <param name="signers">The signers.</param>
    /// <returns>The stages.</returns>
    internal static IReadOnlyList<RouteStage> Parallel(params Guid[] signers) => [Stage([.. signers.Select(static id => (id, ParticipantRole.Sign))])];

    /// <summary>
    /// Signers at once or one after another.
    /// </summary>
    /// <param name="parallel">Whether at once.</param>
    /// <param name="signers">The signers.</param>
    /// <returns>The stages.</returns>
    internal static IReadOnlyList<RouteStage> Signers(bool parallel, params Guid[] signers) => parallel ? Parallel(signers) : Sequence(signers);

    /// <summary>
    /// One stage.
    /// </summary>
    /// <param name="participants">The people and what the route asks of them.</param>
    /// <returns>The stage.</returns>
    internal static RouteStage Stage(params (Guid UserId, ParticipantRole Role)[] participants)
        => new([.. participants.Select(static p => new RouteParticipant(p.UserId, p.Role))]);

    /// <summary>
    /// The participants of a card, stage by stage.
    /// </summary>
    /// <param name="document">The card.</param>
    /// <returns>The participants.</returns>
    internal static IReadOnlyList<DocumentParticipantDto> Participants(this DocumentDetailsDto document) => [.. document.Stages.SelectMany(static s => s.Participants)];
}
