using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// Who may be in a deal room: people who work in the organization and may open documents, and people of other organizations
/// who may in their own, let in as guests. Only people of the organization who hold <c>deals.manage</c> lead a room.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="participants">The people of other organizations.</param>
internal sealed class DealRoomPeople(OrganizationDbContext db, Catalog catalog, ICurrentUser currentUser, ExternalParticipants participants)
{
    /// <summary>
    /// The error of a person who is not in the room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Цієї людини немає серед учасників угоди."));

    /// <summary>
    /// The error of a room that would stay without a lead.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error LastLead() => Error.Conflict(Texts.T("Це останній ведучий угоди. Спершу призначте ще одного."), "deal_room_last_lead");

    /// <summary>
    /// Checks that people may be in a room in a role. Nobody is let in by asking, and nobody lets themselves in from elsewhere.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(IReadOnlyCollection<Guid> people, DealRoomRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(people);
        var ids = people.ToList();
        var holders = await db.GetMembersWithAsync(catalog, role == DealRoomRole.Lead ? Permissions.Deals.Manage : Permissions.Documents.View, cancellationToken);
        var members = await holders.Where(u => ids.Contains(u.Id) && u.Positions.Any()).Select(static u => u.Id).ToListAsync(cancellationToken);
        var rest = ids.Except(members).ToList();
        if (rest.Count == 0)
        {
            return null;
        }

        if (role == DealRoomRole.Lead)
        {
            return Error.Validation(Texts.T("Вести угоду може лише працівник організації, який має дозвіл на це."));
        }

        var eligible = await participants.IsEligibleAsync([.. rest.Where(id => id != currentUser.Id)], Permissions.Documents.View, cancellationToken);
        return rest.Except(eligible).Any()
            ? Error.Validation(Texts.T("Деяких людей не можна додати до угоди: їхній обліковий запис заблоковано, його вже немає або вони не можуть переглядати документи."))
            : null;
    }

    /// <summary>
    /// Lets in the people of other organizations among the new members, once the change passed its rules and right before it
    /// is saved.
    /// </summary>
    /// <param name="people">The new members.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task AdmitAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
        => participants.AdmitAsync([.. people.Where(id => id != currentUser.Id)], Permissions.Documents.View, cancellationToken);

    /// <summary>
    /// Whether nobody but one person leads a room.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they are the last one.</returns>
    public async Task<bool> IsLastLeadAsync(Guid roomId, Guid userId, CancellationToken cancellationToken)
        => !await db.DealRoomMembers.AnyAsync(m => m.RoomId == roomId && m.UserId != userId && m.LeftAt == null && m.Role == DealRoomRole.Lead, cancellationToken);

    /// <summary>
    /// The people in a room who do not work in the organization.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers.</returns>
    public async Task<List<Guid>> GetGuestsAsync(Guid roomId, CancellationToken cancellationToken)
    {
        var positions = db.StaffPositions;
        return await db.DealRoomMembers
            .Where(m => m.RoomId == roomId && m.LeftAt == null && !positions.Any(p => p.UserId == m.UserId))
            .Select(static m => m.UserId)
            .ToListAsync(cancellationToken);
    }
}
