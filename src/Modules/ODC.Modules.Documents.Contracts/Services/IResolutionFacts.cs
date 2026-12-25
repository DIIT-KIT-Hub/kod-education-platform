using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of the resolutions on documents.
/// </summary>
public interface IResolutionFacts
{
    /// <summary>
    /// Reads a resolution as it is now.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when it is gone.</returns>
    Task<ResolutionFactsDto?> GetAsync(Guid resolutionId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads why the last day of a resolution was moved.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason, or <see langword="null"/> when the change is gone.</returns>
    Task<string?> GetDueReasonAsync(Guid resolutionId, Guid changeId, CancellationToken cancellationToken);
}
