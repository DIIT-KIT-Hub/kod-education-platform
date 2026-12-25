using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;

/// <summary>
/// Completes the contract.
/// </summary>
/// <param name="closing">Closes a contract.</param>
internal sealed class CompleteContractHandler(ContractClosing closing) : IRequestHandler<CompleteContractCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(CompleteContractCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return closing.CloseAsync(request.Id, ContractClosure.Completed, request.Day, request.Note, request.ShownChangedAt, cancellationToken);
    }
}
