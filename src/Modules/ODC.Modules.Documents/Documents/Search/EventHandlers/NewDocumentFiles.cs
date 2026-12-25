using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Documents.Search.EventHandlers;

/// <summary>
/// Has the text of a new file read soon, once the request that saved it succeeded.
/// </summary>
/// <param name="queue">The organizations with new files.</param>
/// <param name="organization">The organization of the request.</param>
internal sealed class NewDocumentFiles(DocumentIndexQueue queue, OrganizationContext organization) : IDomainEventHandler<DocumentFileStored>
{
    /// <inheritdoc />
    public Task HandleAsync(DocumentFileStored domainEvent, CancellationToken cancellationToken)
    {
        if (organization.Current is { } current)
        {
            queue.Request(current.Id);
        }

        return Task.CompletedTask;
    }
}
