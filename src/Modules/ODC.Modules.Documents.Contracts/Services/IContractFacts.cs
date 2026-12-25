using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of contracts.
/// </summary>
public interface IContractFacts
{
    /// <summary>
    /// Reads a contract that is in force.
    /// </summary>
    /// <param name="documentId">Its document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> for a contract that is closed, not completed or no contract any more.</returns>
    Task<ContractFactsDto?> GetInForceAsync(Guid documentId, CancellationToken cancellationToken);
}
