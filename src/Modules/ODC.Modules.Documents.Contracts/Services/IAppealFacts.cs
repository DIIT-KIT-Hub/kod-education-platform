using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of the citizens' appeals.
/// </summary>
public interface IAppealFacts
{
    /// <summary>
    /// Reads an appeal as it is now.
    /// </summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when it is gone.</returns>
    Task<AppealFactsDto?> GetAsync(Guid appealId, CancellationToken cancellationToken);
}
