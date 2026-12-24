using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Views.Commands.RecordDocumentView;

/// <summary>
/// Counts the view (the author's own is none).
/// </summary>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="activity">Records the view.</param>
internal sealed class RecordDocumentViewHandler(DocumentService desk, DocumentActivity activity) : IRequestHandler<RecordDocumentViewCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RecordDocumentViewCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await desk.IsVisibleAsync(request.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        await activity.RecordViewAsync(request.Id, cancellationToken);
        return Result.Success();
    }
}
