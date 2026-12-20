using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.RestoreDocument;

/// <summary>
/// Restores the document.
/// </summary>
/// <param name="desk">The shared document rules.</param>
internal sealed class RestoreDocumentHandler(DocumentService desk) : IRequestHandler<RestoreDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(RestoreDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.UpdateAsManagerAsync(request.Id, static document => document.Restore(), AuditActions.DocumentRestored, cancellationToken);
    }
}
