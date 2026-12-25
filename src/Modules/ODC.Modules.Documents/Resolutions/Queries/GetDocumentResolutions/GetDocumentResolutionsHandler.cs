using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;

/// <summary>
/// Reads the resolutions of a document; the notifications about those that concern the reader are read with them. An
/// annex has none: they stand on its main document.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="reader">Describes them.</param>
/// <param name="domainEvents">Tells that the reader saw them.</param>
internal sealed class GetDocumentResolutionsHandler(ResolutionDesk desk, ResolutionReader reader, DomainEvents domainEvents)
    : IRequestHandler<GetDocumentResolutionsQuery, Result<DocumentResolutionsDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentResolutionsDto>> HandleAsync(GetDocumentResolutionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.OpenAsync(request.DocumentId, cancellationToken) is not { } view)
        {
            return DocumentService.NotFound();
        }

        var items = await reader.DescribeAsync(view, cancellationToken);
        foreach (var item in items.Where(i => i.Author.Id == view.UserId || i.Assignees.Any(a => a.CanReport || a.Person.Id == view.UserId)))
        {
            domainEvents.Raise(new ItemSeen(view.UserId, item.Id));
        }

        return new DocumentResolutionsDto(
            items,
            ResolutionDesk.TakesResolutions(view.Document) && await desk.MayWriteAsync(view.Document, cancellationToken),
            await desk.RequiresSignatureAsync(view.Document, cancellationToken));
    }
}
