using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;

/// <summary>
/// Terminates the contract.
/// </summary>
/// <param name="closing">Closes a contract.</param>
internal sealed class TerminateContractHandler(ContractClosing closing) : IRequestHandler<TerminateContractCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(TerminateContractCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return closing.CloseAsync(request.Id, ContractClosure.Terminated, request.Day, request.Reason, request.ShownChangedAt, cancellationToken);
    }
}
