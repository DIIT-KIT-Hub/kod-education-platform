using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// Turns units, positions, groups and people into the recipients of a round: the active members of the organization who hold a
/// position in it, each once. A guest holds none, so nobody of another organization is ever among them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="directory">The positions of people.</param>
internal sealed class AcquaintanceRecipients(OrganizationDbContext db, Catalog catalog, PositionDirectory directory)
{
    /// <summary>
    /// The error code of more people than a round takes.
    /// </summary>
    public const string TooManyCode = "acquaintance_too_many";

    /// <summary>
    /// Expands a choice, in one query.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="choices">What the people are chosen by.</param>
    /// <param name="requiresSignature">Whether they will sign the acknowledgement: one made without a signature does not
    /// count then.</param>
    /// <param name="roundId">A round whose people are left out, if they are added to it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people and how many were left out.</returns>
    public async Task<ExpandedRecipients> ExpandAsync(Document document, IReadOnlyCollection<RecipientChoice> choices, bool requiresSignature, Guid? roundId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count == 0)
        {
            return new ExpandedRecipients([], 0, 0);
        }

        var documentId = document.Id;
        var sha256 = document.File.Sha256;
        var chosen = await SelectAsync(choices, cancellationToken);
        var entries = db.AcquaintanceEntries;
        if (roundId is { } round)
        {
            chosen = chosen.Where(m => !entries.Any(e => e.RoundId == round && e.MemberId == m.Id));
        }

        var able = (await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken)).Select(static m => m.Id);
        var people = await chosen
            .Select(m => new
            {
                m.Id,
                MayOpen = able.Contains(m.Id),
                HasAcknowledged = entries.Any(e => e.MemberId == m.Id
                    && e.DocumentId == documentId
                    && e.State == AcquaintanceEntryState.Acknowledged
                    && e.FileSha256 == sha256
                    && (!requiresSignature || e.Signature != null)),
            })
            .ToListAsync(cancellationToken);
        var asked = people.Where(static p => p.MayOpen && !p.HasAcknowledged).Select(static p => p.Id).ToList();
        return new ExpandedRecipients(asked, people.Count(static p => p.HasAcknowledged), people.Count(static p => !p.MayOpen && !p.HasAcknowledged));
    }

    /// <summary>
    /// Adds people to a round with the positions they hold now. The caller saves.
    /// </summary>
    /// <param name="round">The round.</param>
    /// <param name="people">The people, nobody of whom is in it.</param>
    /// <param name="already">How many people the round has.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task AddAsync(AcquaintanceRound round, IReadOnlyList<Guid> people, int already, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(people);
        var positions = await directory.GetPrimaryAsync(people, cancellationToken);
        var recipients = new List<AcquaintanceRecipient>(people.Count);
        foreach (var person in people)
        {
            var held = positions.GetValueOrDefault(person);
            recipients.Add(new AcquaintanceRecipient(person, held?.UnitId, held?.UnitName, held?.Title ?? held?.RoleName));
        }

        db.AcquaintanceEntries.AddRange(round.Add(recipients, already, now));
    }

    /// <summary>
    /// Remembers in a round the units, positions and groups its people were chosen by.
    /// </summary>
    /// <param name="round">The round.</param>
    /// <param name="choices">The choice; people named one by one are only entries.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal of something that is not there, or <see langword="null"/>.</returns>
    public async Task<Error?> RememberAsync(AcquaintanceRound round, IReadOnlyCollection<RecipientChoice> choices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(choices);
        var units = (await UnitHierarchy.LoadAsync(db, catalog, cancellationToken)).Names;
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var groupIds = choices.Where(static c => c.Kind == AcquaintanceSourceKind.Group).Select(static c => c.Id).ToList();
        var groups = await db.SignerGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(static g => g.Id, static g => g.Name, cancellationToken);
        foreach (var choice in choices.Where(static c => c.Kind != AcquaintanceSourceKind.Person).Distinct())
        {
            string? name = null;
            if (choice.Kind == AcquaintanceSourceKind.Group)
            {
                name = groups.GetValueOrDefault(choice.Id);
            }
            else if (units.TryGetValue(choice.Id, out var unit))
            {
                name = choice.Kind == AcquaintanceSourceKind.Unit ? unit : NameOf(roles, choice.RoleId, unit);
            }

            if (name is null)
            {
                return Error.Validation(Texts.T("Обраний підрозділ, посаду або групу вже видалено. Оберіть отримувачів ще раз."));
            }

            round.AddSource(new AcquaintanceSource(round.Id, choice.Kind, choice.Id, choice.Kind == AcquaintanceSourceKind.Position ? choice.RoleId : null, choice.WithSubUnits, name));
        }

        return null;
    }

    /// <summary>
    /// The name of a position.
    /// </summary>
    /// <param name="roles">The catalog of the roles.</param>
    /// <param name="roleId">The role.</param>
    /// <param name="unit">The name of the unit.</param>
    /// <returns>The name, or <see langword="null"/> without such a role.</returns>
    private static string? NameOf(IReadOnlyDictionary<Guid, CatalogRole> roles, Guid? roleId, string unit)
        => roleId is { } id && roles.TryGetValue(id, out var role) ? $"{role.Name}, {unit}" : null;

    /// <summary>
    /// The people of the organization a choice names.
    /// </summary>
    /// <param name="choices">The choice.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query of the people.</returns>
    private async Task<IQueryable<Member>> SelectAsync(IReadOnlyCollection<RecipientChoice> choices, CancellationToken cancellationToken)
    {
        var hierarchy = choices.Any(static c => c.WithSubUnits) ? await UnitHierarchy.LoadAsync(db, catalog, cancellationToken) : null;
        var units = choices.Where(static c => c.Kind == AcquaintanceSourceKind.Unit).SelectMany(UnitsOf).Distinct().ToList();
        var groups = choices.Where(static c => c.Kind == AcquaintanceSourceKind.Group).Select(static c => c.Id).Distinct().ToList();
        var named = choices.Where(static c => c.Kind == AcquaintanceSourceKind.Person).Select(static c => c.Id).Distinct().ToList();

        var staff = db.StaffPositions.AsNoTracking();
        var holders = staff.Where(static _ => false).Select(static p => p.UserId);
        foreach (var position in choices.Where(static c => c.Kind == AcquaintanceSourceKind.Position && c.RoleId is not null).GroupBy(static c => c.RoleId!.Value))
        {
            var role = position.Key;
            var places = position.SelectMany(UnitsOf).Distinct().ToList();
            holders = holders.Union(staff.Where(p => p.RoleId == role && places.Contains(p.OrganizationUnitId)).Select(static p => p.UserId));
        }

        var grouped = db.SignerGroupMembers.AsNoTracking().Where(g => groups.Contains(g.GroupId)).Select(static g => g.UserId);
        return db.Members.AsNoTracking()
            .Where(static m => m.IsActive && m.Positions.Any())
            .Where(m => named.Contains(m.Id)
                || m.Positions.Any(p => units.Contains(p.OrganizationUnitId))
                || grouped.Contains(m.Id)
                || holders.Contains(m.Id));

        IEnumerable<Guid> UnitsOf(RecipientChoice choice)
            => choice.WithSubUnits && hierarchy is not null ? hierarchy.WithDescendants([choice.Id]) : [choice.Id];
    }
}
