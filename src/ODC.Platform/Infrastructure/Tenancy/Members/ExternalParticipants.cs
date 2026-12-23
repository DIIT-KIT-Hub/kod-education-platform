using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Dtos;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// People of other organizations who take part in the organization of the request (a signer of its document, a member of
/// its chat, a platform administrator at work there): an active account that holds the permission in one of its own
/// organizations. Their profiles are copied into the organization's database, so its documents and chats point at a
/// member as for its own people, and a <see cref="Participation"/> is recorded in the master database once the change that
/// admits them is saved (<see cref="GuestsAdmitted"/>, <see cref="GuestAdmission"/>), so a refused change grants nothing;
/// they never get a membership there, and in that organization they act as guests (<see cref="OrganizationAccess.Guest"/>).
/// </summary>
/// <param name="master">The master database (accounts, memberships, participations).</param>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="permissions">The permissions of accounts in their organizations.</param>
/// <param name="cache">The access cache (the permissions of a person).</param>
/// <param name="memberships">Records participations.</param>
/// <param name="events">Raises <see cref="GuestsAdmitted"/>.</param>
/// <param name="registry">The registry of organizations (the names shown next to people of other organizations).</param>
/// <param name="scopes">Copies profiles in a unit of work of their own, so the request's pending changes stay unsaved.</param>
public sealed class ExternalParticipants(
    MasterDbContext master,
    OrganizationDbContext db,
    OrganizationContext organization,
    IAccountPermissions permissions,
    AccessCache cache,
    Memberships memberships,
    DomainEvents events,
    OrganizationRegistry registry,
    OrganizationScopes scopes)
{
    /// <summary>
    /// Gets a value indicating whether the person of the request may let people of other organizations in: a member or
    /// a platform administrator (or the server itself). A guest never admits anyone, so a chat or a document a guest
    /// takes part in brings no third person in.
    /// </summary>
    private bool MayAdmit => organization.Access is OrganizationAccess.Member or OrganizationAccess.Platform or OrganizationAccess.System;

    /// <summary>
    /// Admits the people of other organizations among the given ones who hold a permission in an organization of theirs:
    /// copies their profiles into the organization's database (again, when they are already known there) and records
    /// their participation once the request succeeded. Called right before the request saves its change.
    /// </summary>
    /// <param name="userIds">The people (members of the organization are left out).</param>
    /// <param name="permission">The permission they need (e.g. <c>documents.sign</c>, <c>chats.use</c>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people admitted.</returns>
    public async Task<IReadOnlyList<Guid>> AdmitAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
    {
        var admitted = await GetEligibleUsersAsync(userIds, permission, cancellationToken);
        await CopyAsync(admitted, cancellationToken);
        if (admitted.Count > 0)
        {
            events.Raise(new GuestsAdmitted(organization.Require().Id, [.. admitted.Select(static u => u.Id)]));
        }

        return [.. admitted.Select(static u => u.Id)];
    }

    /// <summary>
    /// Copies the profiles of the people of other organizations among the given ones who could be admitted
    /// (<see cref="IsEligibleAsync"/>) without admitting them: a draft may name them, and its rows point at a member, but
    /// nothing opens to them until it is sent (audit finding OBJ-09; <see cref="AdmitAsync"/> then).
    /// </summary>
    /// <param name="userIds">The people (members of the organization are left out).</param>
    /// <param name="permission">The permission they need.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task IntroduceAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
        => await CopyAsync(await GetEligibleUsersAsync(userIds, permission, cancellationToken), cancellationToken);

    /// <summary>
    /// Finds who among the given people of other organizations could be admitted (an active account holding the
    /// permission in an organization of theirs) without admitting anyone: the check of a request, before its other rules
    /// have been checked.
    /// </summary>
    /// <param name="userIds">The people (members of the organization are left out).</param>
    /// <param name="permission">The permission they need.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people who could be admitted.</returns>
    public async Task<IReadOnlyList<Guid>> IsEligibleAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
        => [.. (await GetEligibleUsersAsync(userIds, permission, cancellationToken)).Select(static u => u.Id)];

    /// <summary>
    /// Describes people of other organizations by their identifiers without admitting or copying anyone (a saved route
    /// names them before any document does): only while they could be admitted (<see cref="IsEligibleAsync"/>), their
    /// organizations in place of the position and no e-mail, as <see cref="SearchAsync"/> answers.
    /// </summary>
    /// <param name="userIds">The people (members of the organization are left out).</param>
    /// <param name="permission">The permission they need.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people who could be admitted.</returns>
    public async Task<IReadOnlyList<UserLookupItemDto>> DescribeEligibleAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
    {
        var people = (await GetEligibleUsersAsync(userIds, permission, cancellationToken))
            .Select(static u => new UserLookupItemDto(u.Id, u.FullName, string.Empty, null, u.PhotoId))
            .ToList();
        return await DescribeGuestsAsync(people, cancellationToken);
    }

    /// <summary>
    /// The people of other organizations a member let in here (signers, chat members): of the profile copies without a
    /// position, only they may be offered in the organization's pickers. People who left are not.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers.</returns>
    public async Task<List<Guid>> GetAdmittedAsync(CancellationToken cancellationToken)
    {
        var here = organization.Require().Id;
        return await master.Participations.AsNoTracking().Where(p => p.OrganizationId == here && p.Admitted).Select(static p => p.UserId).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Finds who among people who do not hold a permission by a position here may use it here all the same: the guests a
    /// member let in (<see cref="GetAdmittedAsync"/>) who hold it in an organization of theirs, and platform administrators,
    /// who hold everything everywhere — as <see cref="OrganizationPermissions.Effective"/> decides for their own requests.
    /// What they hold elsewhere is read in one pass and again a minute later.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="permission">The permission (one of <see cref="OrganizationPermissions.Participant"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those who may.</returns>
    public async Task<List<Guid>> FindHoldersAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().Order().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var unions = await cache.GetAsync($"unions:{string.Join(',', ids)}", () => permissions.GetUnionsAsync(ids, cancellationToken));
        var working = await db.StaffPositions.AsNoTracking().Where(p => ids.Contains(p.UserId)).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken);
        var here = organization.Require().Id;
        var guests = await master.Participations.AsNoTracking()
            .Where(p => p.OrganizationId == here && p.Admitted && ids.Contains(p.UserId))
            .Select(static p => p.UserId)
            .ToListAsync(cancellationToken);
        return ids.FindAll(id => unions.TryGetValue(id, out var held)
            && (OrganizationPermissions.IsPlatformAdministrator(held)
                || (held.Contains(permission) && guests.Contains(id) && !working.Contains(id))));
    }

    /// <summary>
    /// Names the organizations of the guests among people found here (copies of people of other organizations have no
    /// position here): their organizations stand in place of the position, and the e-mail is left out, as
    /// <see cref="SearchAsync"/> leaves it out — the staff of another organization tell their addresses themselves (audit
    /// finding OBJ-06). Every list of people a picker or a form shows goes through here.
    /// </summary>
    /// <param name="people">The people found.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people, guests described.</returns>
    public async Task<List<UserLookupItemDto>> DescribeGuestsAsync(List<UserLookupItemDto> people, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(people);
        var guests = people.Where(static p => string.IsNullOrEmpty(p.Position)).Select(static p => p.Id).ToList();
        if (guests.Count == 0)
        {
            return people;
        }

        var here = organization.Require().Id;
        var homes = (await master.Memberships.AsNoTracking()
                .Where(m => guests.Contains(m.UserId) && m.OrganizationId != here)
                .OrderBy(static m => m.CreatedAt)
                .Select(static m => new { m.UserId, m.OrganizationId })
                .ToListAsync(cancellationToken))
            .GroupBy(static m => m.UserId)
            .ToDictionary(static g => g.Key, static g => g.Select(static m => m.OrganizationId).ToList());
        var result = new List<UserLookupItemDto>(people.Count);
        foreach (var person in people)
        {
            if (!string.IsNullOrEmpty(person.Position))
            {
                result.Add(person);
                continue;
            }

            var names = homes.TryGetValue(person.Id, out var organizations) ? await GetNamesAsync(organizations, cancellationToken) : person.Position;
            result.Add(person with { Position = names, Email = string.Empty });
        }

        return result;
    }

    /// <summary>
    /// Finds a person of another organization for a picker (a signer, a chat partner) by the exact e-mail only: a
    /// directory of every organization's people (names, photos, where they work) must not be walked by typing letters.
    /// An active account working elsewhere but not here, holding the permission in an organization of theirs; their
    /// organization stands in place of the position and the e-mail is not repeated.
    /// </summary>
    /// <param name="search">What was typed: an e-mail address, or nothing is searched.</param>
    /// <param name="permission">The permission they need.</param>
    /// <param name="exclude">A person to leave out (the one who searches).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person, or nobody.</returns>
    public async Task<List<UserLookupItemDto>> SearchAsync(string? search, string permission, Guid? exclude, CancellationToken cancellationToken)
    {
        if (!MayAdmit || EmailAddress.Normalize(search?.Trim()) is not { } email)
        {
            return [];
        }

        var here = organization.Require().Id;
        var normalized = email.ToUpperInvariant();
        var found = await master.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized
                && u.IsActive
                && u.Id != exclude
                && master.Memberships.Any(m => m.UserId == u.Id && m.OrganizationId != here)
                && !master.Memberships.Any(m => m.UserId == u.Id && m.OrganizationId == here))
            .Select(u => new
            {
                u.Id,
                Name = u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty),
                u.PhotoId,
                Organizations = master.Memberships.Where(m => m.UserId == u.Id).OrderBy(static m => m.CreatedAt).Select(static m => m.OrganizationId).ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return found is null || !await HoldsPermissionAsync(found.Id, permission, cancellationToken)
            ? []
            : [new UserLookupItemDto(found.Id, found.Name, string.Empty, await GetNamesAsync(found.Organizations, cancellationToken), found.PhotoId)];
    }

    /// <summary>
    /// Makes sure a platform administrator at work in an organization they are no member of has a profile copy there, so
    /// what they create can point at them, and a participation that is no admission: their copy is kept up to date and
    /// their notifications there are read, but they get no guest's powers. Checked once a minute per person.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task EnsurePresentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var here = organization.Require().Id;
        await cache.GetAsync($"present:{userId}:{here}", async () =>
        {
            if (!await db.Members.AnyAsync(m => m.Id == userId, cancellationToken)
                && await master.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken) is { } user)
            {
                await CopyAsync([user], cancellationToken);
            }

            // Nothing waits for a change to be saved here: the person is at work in the organization already.
            await memberships.ParticipateAsync(here, [userId], admitted: false, cancellationToken);

            return true;
        });
    }

    /// <summary>
    /// The names of organizations (abbreviations where there are), for the place of a position.
    /// </summary>
    /// <param name="organizations">The organizations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names, comma-separated.</returns>
    private async Task<string> GetNamesAsync(List<Guid> organizations, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        foreach (var id in organizations)
        {
            if (await registry.FindAsync(id, cancellationToken) is { } place)
            {
                names.Add(place.ShortName ?? place.Name);
            }
        }

        return string.Join(", ", names);
    }

    /// <summary>
    /// Whether a person holds a permission in an organization of theirs (read again a minute after the last time).
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when held.</returns>
    private async Task<bool> HoldsPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken)
        => (await cache.GetAsync($"union:{userId}", () => permissions.GetUnionAsync(userId, cancellationToken))).Contains(permission);

    /// <summary>
    /// Finds the accounts among the given people of other organizations that may take part here.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="permission">The permission they need.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accounts.</returns>
    private async Task<List<User>> GetEligibleUsersAsync(IReadOnlyCollection<Guid> userIds, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var here = organization.Require().Id;
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0 || !MayAdmit)
        {
            return [];
        }

        var members = await master.Memberships.Where(m => m.OrganizationId == here && ids.Contains(m.UserId)).Select(static m => m.UserId).ToListAsync(cancellationToken);
        var outside = ids.Except(members).ToList();
        var eligible = new List<User>();
        if (outside.Count == 0)
        {
            return eligible;
        }

        foreach (var user in await master.Users.AsNoTracking().Where(u => outside.Contains(u.Id) && u.IsActive).ToListAsync(cancellationToken))
        {
            if (await HoldsPermissionAsync(user.Id, permission, cancellationToken))
            {
                eligible.Add(user);
            }
        }

        return eligible;
    }

    /// <summary>
    /// Copies the profiles of people into the organization's database (in a unit of work of its own: the request's pending
    /// changes are saved only by the request). A copy without a participation grants nothing.
    /// </summary>
    /// <param name="people">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyAsync(List<User> people, CancellationToken cancellationToken)
    {
        if (people.Count == 0)
        {
            return;
        }

        var profiles = people.Select(MemberProfile.Of).ToList();
        await scopes.RunAsync(organization.Require(), services => MemberSync.CopyAsync(services.GetRequiredService<OrganizationDbContext>(), profiles, cancellationToken));
    }
}
