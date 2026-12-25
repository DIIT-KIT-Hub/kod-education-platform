using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of the rounds of acquaintance.
/// </summary>
public interface IAcquaintanceFacts
{
    /// <summary>
    /// Reads a round.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when there is no such round.</returns>
    Task<AcquaintanceFactsDto?> GetRoundAsync(Guid roundId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the people of one batch an open round still waits for.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <param name="batch">The batch, from 1.</param>
    /// <param name="addedBefore">Only people added before this moment, or <see langword="null"/> for all of them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    Task<IReadOnlyList<Guid>> GetAwaitedAsync(Guid roundId, int batch, DateTimeOffset? addedBefore, CancellationToken cancellationToken);
}
