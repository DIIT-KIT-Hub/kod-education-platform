using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The rules of the documents of the deal rooms: a lead puts there only a document they may manage themselves, so nobody
/// opens another person's document to the other side.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="domainEvents">Tells whose notifications lose their text.</param>
internal sealed class DealRoomPapers(OrganizationDbContext db, ICurrentUser currentUser, IAccessScope accessScope, DocumentVisibility visibility, DomainEvents domainEvents)
{
    /// <summary>
    /// The lock of the documents of one room: their number and their order (<see cref="CountLimits"/>).
    /// </summary>
    public const string DocumentsLock = "deal-room-documents";

    /// <summary>
    /// The error of a document that is not in the room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotInRoom() => Error.NotFound(Texts.T("Цього документа немає в угоді."));

    /// <summary>
    /// The error of a document the user may not put into a room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unavailable()
        => Error.Conflict(Texts.T("Цей документ не можна додати до угоди. Додати можна лише основний документ не з архіву, автором якого Ви є або яким керуєте."), "deal_room_document_unavailable");

    /// <summary>
    /// The error of whoever does not manage the document.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotManage() => Error.Forbidden(Texts.T("Це може зробити лише автор документа або той, хто керує документами його підрозділу."));

    /// <summary>
    /// The documents among those given that the user manages: their own while they author documents here, and those of the
    /// units where a position lets them manage documents (the rule of <see cref="DocumentService.MayManageAsync"/>).
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public async Task<IQueryable<Document>> FilterManagedAsync(IQueryable<Document> documents, CancellationToken cancellationToken)
    {
        if (visibility.IsGuest)
        {
            return documents.Where(static _ => false);
        }

        var author = currentUser.Has(Permissions.Documents.Create) ? currentUser.Id : null;
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (scope.Units is not { } kept)
        {
            return documents;
        }

        var units = kept.ToList();
        return documents.Where(d => d.AuthorId == author || units.Contains(d.OrganizationUnitId));
    }

    /// <summary>
    /// Whether the user manages a document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    public async Task<bool> ManagesAsync(Guid documentId, CancellationToken cancellationToken)
        => await (await FilterManagedAsync(db.Documents.AsNoTracking().Where(d => d.Id == documentId), cancellationToken)).AnyAsync(cancellationToken);

    /// <summary>
    /// The documents the user may put into a room: main ones, not in the archive, which they see and manage.
    /// </summary>
    /// <param name="documents">The documents they see.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public Task<IQueryable<Document>> FilterOfferableAsync(IQueryable<Document> documents, CancellationToken cancellationToken)
        => FilterManagedAsync(documents.Where(static d => d.PackageId == null && d.Status != DocumentStatus.Archived), cancellationToken);

    /// <summary>
    /// Takes the text out of the notifications about a document of everybody whom only the room showed it to: not of its
    /// author, of the people on its route, nor of those another room shows it to.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task WithholdAsync(Guid roomId, Guid documentId, CancellationToken cancellationToken)
    {
        var documents = db.Set<Document>();
        var steps = db.Set<DocumentSigner>();
        var places = db.DealRoomMembers;
        var others = db.DealRoomDocuments.Where(d => d.DocumentId == documentId && d.RoomId != roomId);
        var people = await places.AsNoTracking()
            .Where(m => m.RoomId == roomId && m.LeftAt == null)
            .Select(static m => m.UserId)
            .Where(id => !documents.Any(d => d.Id == documentId && d.AuthorId == id)
                && !steps.Any(s => s.DocumentId == documentId && s.UserId == id)
                && !places.Any(m => m.UserId == id && m.LeftAt == null && others.Any(d => d.RoomId == m.RoomId)))
            .ToListAsync(cancellationToken);
        if (people.Count > 0)
        {
            domainEvents.Raise(new ItemWithheld(documentId, people));
        }
    }
}
