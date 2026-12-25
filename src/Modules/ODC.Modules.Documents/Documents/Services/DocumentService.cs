using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// What the document slices share: who sees a document (<see cref="DocumentVisibility"/>), the units an author may file
/// under, the notifications about the progress of signing and author-only state changes.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The units of the user's positions.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="packages">Reads documents with their annexes and records what happens to them.</param>
/// <param name="participants">Admits participants from other organizations.</param>
/// <param name="addressing">Finds the people of the steps addressed to positions and groups.</param>
/// <param name="registration">Saves the change and gives the document the number it is due.</param>
/// <param name="seals">Who may be asked for the seal of an organization.</param>
/// <param name="annulment">Takes the acts of annulment to the archive with their document.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentService(
    OrganizationDbContext db,
    Catalog catalog,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    DocumentVisibility visibility,
    DocumentPackages packages,
    ExternalParticipants participants,
    RouteAddressing addressing,
    RegistrationCompletion registration,
    SealKeepers seals,
    AnnulmentOutcome annulment,
    TimeProvider timeProvider)
{
    /// <summary>
    /// How many times a change is saved again when concurrent signers of a parallel route keep saving first.
    /// </summary>
    public const int MaxSaveAttempts = 3;

    /// <summary>
    /// The error code of "another signer holds the signing turn" (the browser waits and asks again).
    /// </summary>
    public const string SigningTurnErrorCode = "signing_turn";

    /// <summary>
    /// The error of a document the user cannot see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Документ не знайдено."));

    /// <summary>
    /// The error of a user without <c>documents.sign</c>.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotSign() => Error.Forbidden(Texts.T("У Вас немає права підписувати документи."));

    /// <summary>
    /// The permission a participant of a role needs in an organization of theirs: signing for a signer, else only to open
    /// the document.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The permission.</returns>
    public static string PermissionOf(ParticipantRole role) => role switch
    {
        ParticipantRole.Sign => Permissions.Documents.Sign,
        ParticipantRole.Seal => Permissions.Documents.Seal,
        _ => Permissions.Documents.View,
    };

    /// <summary>
    /// Maps a signature format to the MIME type of its file (the name comes from <see cref="SignedFileName"/>).
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The MIME type.</returns>
    public static string GetSignatureContentType(SignatureFormat format) => format switch
    {
        SignatureFormat.XAdES => "application/xml",
        SignatureFormat.PAdES => "application/pdf",
        SignatureFormat.AsicS => "application/vnd.etsi.asic-s+zip",
        SignatureFormat.AsicE => "application/vnd.etsi.asic-e+zip",
        _ => "application/pkcs7-signature",
    };

    /// <summary>
    /// Checks whether the current user can see the document.
    /// </summary>
    /// <param name="id">The document identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when visible.</returns>
    public async Task<bool> IsVisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.Has(Permissions.Documents.View))
        {
            return false;
        }

        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => d.Id == id), cancellationToken);
        return await visible.AnyAsync(cancellationToken);
    }

    /// <summary>
    /// Finds a document with its annexes for a change of all of them. A document the user cannot see does not exist for
    /// them; an annex is changed only with its main document.
    /// </summary>
    /// <param name="query">The documents with what the change needs of each.</param>
    /// <param name="id">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package, or the refusal.</returns>
    public async Task<Result<DocumentPackage>> FindPackageAsync(IQueryable<Document> query, Guid id, CancellationToken cancellationToken)
    {
        var package = await packages.LoadAsync(query, id, cancellationToken);
        if (package is null || !await IsVisibleAsync(id, cancellationToken))
        {
            return NotFound();
        }

        return package.Main.Id == id ? package : DocumentPackages.InPackage();
    }

    /// <summary>
    /// The refusal of a signer while another one holds the signing turn, naming the holder.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="userId">The signer.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when nobody else holds the turn.</returns>
    public async Task<Error?> CheckTurnAsync(Document document, Guid userId, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.IsSigningTurnHeldByOther(userId, moment)
            ? new Error(
                SigningTurnErrorCode,
                Texts.T("Документ зараз підписує {0}. Додати свій підпис можна буде, щойно він завершить.", await GetTurnHolderAsync(document, cancellationToken)),
                ErrorType.Conflict)
            : null;
    }

    /// <summary>
    /// The refusal of the author who would take the document from under a signer: while another person holds the signing
    /// turn, the document is neither withdrawn nor given another file. The turn ends by itself
    /// (<see cref="SignatureChain.TurnDuration"/>, at most <see cref="SignatureChain.LongestTurn"/>), so the author only
    /// waits.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="userId">The author.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when nobody else holds the turn.</returns>
    public async Task<Error?> CheckNobodySignsAsync(Document document, Guid userId, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.IsSigningTurnHeldByOther(userId, moment)
            ? new Error(
                SigningTurnErrorCode,
                Texts.T("Документ зараз підписує {0}. Спробуйте за кілька хвилин, коли підписання завершиться.", await GetTurnHolderAsync(document, cancellationToken)),
                ErrorType.Conflict)
            : null;
    }

    /// <summary>
    /// The refusal of the author who would take a package from under a signer of any of its documents
    /// (<see cref="CheckNobodySignsAsync(Document, Guid, DateTimeOffset, CancellationToken)"/>).
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="userId">The author.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when nobody else holds a turn.</returns>
    public async Task<Error?> CheckNobodySignsAsync(DocumentPackage package, Guid userId, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        foreach (var document in package.Documents)
        {
            if (await CheckNobodySignsAsync(document, userId, moment, cancellationToken) is { } signing)
            {
                return signing;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds which of the given places on a route it may have now: signers who may sign (<see cref="GetPossibleSignersAsync"/>)
    /// and other participants who may open documents (<see cref="GetPossibleReadersAsync"/>). Nobody is admitted by asking
    /// (see <see cref="ExternalParticipants"/>). A place addressed to a position or a group is not judged here
    /// (<see cref="RouteAddressing"/>), nor is a person without an account (<see cref="Invitee"/>).
    /// </summary>
    /// <param name="route">The people with their roles.</param>
    /// <param name="unitId">The unit of the document, whose organization's seal is asked for, or <see langword="null"/> for a route of no document yet.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The places a route may have.</returns>
    public async Task<IReadOnlySet<RouteParticipant>> GetPossibleParticipantsAsync(IReadOnlyCollection<RouteParticipant> route, Guid? unitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        var named = route.Where(static p => p.IsPerson).ToList();
        var signers = await GetPossibleSignersAsync([.. named.Where(static p => p.Role == ParticipantRole.Sign).Select(static p => p.UserId).Distinct()], cancellationToken);
        var keepers = await seals.FindAsync([.. named.Where(static p => p.Role == ParticipantRole.Seal).Select(static p => p.UserId).Distinct()], unitId, cancellationToken);
        var readers = await GetPossibleReadersAsync([.. named.Where(static p => !RouteRules.ActsWithKey(p.Role)).Select(static p => p.UserId).Distinct()], cancellationToken);
        return named
            .Where(p => p.Role switch
            {
                ParticipantRole.Sign => signers.Contains(p.UserId),
                ParticipantRole.Seal => keepers.Contains(p.UserId),
                _ => readers.Contains(p.UserId),
            })
            .ToHashSet();
    }

    /// <summary>
    /// Checks the participants of a route (<see cref="GetPossibleParticipantsAsync"/>).
    /// </summary>
    /// <param name="route">The people with their roles.</param>
    /// <param name="unitId">The unit of the document, whose organization's seal is asked for, or <see langword="null"/> for a route of no document yet.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/> when everyone may take part in their role.</returns>
    public async Task<Error?> CheckParticipantsAsync(IReadOnlyCollection<RouteParticipant> route, Guid? unitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        var possible = await GetPossibleParticipantsAsync(route, unitId, cancellationToken);
        return route.All(p => !p.IsPerson || possible.Contains(p))
            ? null
            : Error.Validation(Texts.T("Деяких учасників маршруту заблоковано, вже немає в кабінеті або вони не мають потрібних прав. Приберіть їх із маршруту або змініть їхню роль."));
    }

    /// <summary>
    /// Admits the participants of other organizations (their participation and profile copies; whatever their role on the
    /// route), once the document passed its rules and right before it is saved with its participants told (<see cref="Document.IsSent"/>); a draft only gets the
    /// profile copies its route points at and lets nobody in (audit finding OBJ-09). Nobody admits themselves. Only participants whose admission to this route stands
    /// are admitted (again: a lost admission is repaired by the next save): a person who left the organization after
    /// the author put them on the route stays out (<see cref="DocumentSigner.AdmittedAt"/> not after
    /// <c>Member.LeftAt</c>, as <see cref="RouteParticipation"/> counts it), so saving a draft that still lists them
    /// lets nobody back in; only taking them off and putting them on again does (review R2-Q02).
    /// </summary>
    /// <param name="document">The document with its route set. The people of its skipped stages are not let in either: only their profile copies are
    /// kept for the author, who gets the stages back when they correct the document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task AdmitSignersAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Nobody is let in as a keeper of the seal: only the people who work here put it.
        var signers = document.Signers.Where(s => s.UserId != currentUser.Id && s.Role != ParticipantRole.Seal).ToList();
        var ids = signers.Select(static s => s.UserId).ToList();
        var left = await db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.LeftAt != null)
            .Select(static m => new { m.Id, m.LeftAt })
            .ToDictionaryAsync(static m => m.Id, static m => m.LeftAt!.Value, cancellationToken);
        var standing = signers.Where(s => !left.TryGetValue(s.UserId, out var departure) || departure < s.AdmittedAt);
        foreach (var group in standing.GroupBy(static s => PermissionOf(s.Role), static s => s.UserId))
        {
            if (document.IsSent)
            {
                await participants.AdmitAsync([.. group], group.Key, cancellationToken);
            }
            else
            {
                await participants.IntroduceAsync([.. group], group.Key, cancellationToken);
            }
        }

        var skipped = document.ConditionalStages
            .SelectMany(static s => s.Skipped?.Places ?? [])
            .Where(p => p.Address is null && p.Role != ParticipantRole.Seal && p.UserId != currentUser.Id);
        foreach (var group in skipped.GroupBy(static p => PermissionOf(p.Role), static p => p.UserId))
        {
            await participants.IntroduceAsync([.. group], group.Key, cancellationToken);
        }
    }

    /// <summary>
    /// Returns the units the current user may register documents in, in tree order: authors file documents under the units
    /// of the positions that let them author; the organization or system-wide viewers anywhere they can see.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    public async Task<IReadOnlyList<UnitOptionDto>> GetAuthorUnitsAsync(CancellationToken cancellationToken)
    {
        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var units = await db.OrganizationUnits
            .AsNoTracking()
            .Where(static u => u.IsActive)
            .Select(u => new { u.Id, u.ParentId, u.Name, u.Code, IsOrganization = organizationTypes.Contains(u.TypeId), u.SortOrder })
            .ToListAsync(cancellationToken);

        var everywhere = currentUser.Has(Permissions.Documents.ViewAll);
        var organizations = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.ViewOrganization, cancellationToken);
        var own = await accessScope.GetUnitScopeAsync(Permissions.Documents.Create, cancellationToken);

        var children = units.ToLookup(static u => u.ParentId);
        var result = new List<UnitOptionDto>(units.Count);
        void Walk(Guid? parentId, int depth)
        {
            foreach (var unit in children[parentId].OrderBy(static u => u.SortOrder).ThenBy(static u => u.Name, StringComparer.CurrentCulture))
            {
                if (everywhere || organizations.Contains(unit.Id) || own.Contains(unit.Id))
                {
                    result.Add(new UnitOptionDto(unit.Id, unit.Name, unit.Code, unit.IsOrganization, depth));
                }

                Walk(unit.Id, depth + 1);
            }
        }

        Walk(null, 0);
        return result;
    }

    /// <summary>
    /// Whether the current user may archive or delete a document they see: its author while they may author documents
    /// here (<c>documents.create</c>), or anyone with <c>documents.manage</c> in the organization of its unit (audit
    /// finding TEN-07: a records clerk of one nested organization manages nothing of another). Both are powers of people who work in the
    /// organization: a former member who came back as a guest touches none of their old documents (review R2-T01).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> MayManageAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return (document.AuthorId == currentUser.Id && currentUser.Has(Permissions.Documents.Create))
            || (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken)).Contains(document.OrganizationUnitId);
    }

    /// <summary>
    /// Loads a document with its annexes as their author, applies a state transition to all of them and saves it.
    /// </summary>
    /// <param name="id">The main document's identifier.</param>
    /// <param name="mutation">The transition.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="check">What else must hold before the transition (<see langword="null"/> for nothing): returns the
    /// refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> UpdateAsAuthorAsync(Guid id, Action<DocumentPackage> mutation, string auditAction, Func<DocumentPackage, Task<Error?>>? check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        // A document the user cannot see does not exist for them (404 before 403, so nothing tells it apart).
        var found = await FindPackageAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion), id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        var document = package.Main;
        if (document.AuthorId != me || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Цю дію може виконати лише автор документа."));
        }

        if (check is not null && await check(package) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            mutation(package);
            packages.Record(auditAction, package);
            if (document.IsSent)
            {
                await AdmitSignersAsync(document, cancellationToken);
                _ = await addressing.OpenAsync(package, timeProvider.GetUtcNow(), cancellationToken);
            }

            await registration.SaveAsync(package, cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Loads a document with its annexes as their author or a document manager (<see cref="MayManageAsync"/>), moves all of
    /// them to the archive or back and saves it.
    /// </summary>
    /// <param name="id">The main document's identifier.</param>
    /// <param name="mutation">The transition.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> UpdateAsManagerAsync(Guid id, Action<DocumentPackage> mutation, string auditAction, CancellationToken cancellationToken)
    {
        if (currentUser.Id is null)
        {
            return Error.Unauthorized();
        }

        var found = await FindPackageAsync(db.Documents.Include(static d => d.AnnulledSignatures), id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        if (!await MayManageAsync(package.Main, cancellationToken))
        {
            return Error.Forbidden();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            mutation(package);
            packages.Record(auditAction, package);
            await annulment.FollowArchiveAsync(package, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Finds who among the given people may sign on a route: active members of the organization (with a position here)
    /// and people of other organizations who sign documents in their own.
    /// </summary>
    /// <param name="ids">The people (distinct).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those a route may name as signers.</returns>
    private async Task<IReadOnlySet<Guid>> GetPossibleSignersAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        // A profile copy without a position here (a person who left, a platform administrator) is no member: such a person
        // signs only as anyone of another organization would. A member is asked for a signature only while a position or
        // an individual permission lets them sign here, like the other roles need the right to open documents: a route
        // that waits for a person who may not sign would never end.
        var holders = await db.GetMembersWithAsync(catalog, Permissions.Documents.Sign, cancellationToken);
        var members = await holders.Where(u => ids.Contains(u.Id) && u.Positions.Any()).Select(static u => u.Id).ToListAsync(cancellationToken);
        return await WithEligibleAsync(ids, members, Permissions.Documents.Sign, cancellationToken);
    }

    /// <summary>
    /// Finds who among the given people may approve or acknowledge a document, or be told of it: active members of the
    /// organization who may open documents, and people of other organizations who may in their own.
    /// </summary>
    /// <param name="ids">The people (distinct).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those a route may name in a role without a signature.</returns>
    private async Task<IReadOnlySet<Guid>> GetPossibleReadersAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var holders = await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken);
        var members = await holders.Where(u => ids.Contains(u.Id) && u.Positions.Any()).Select(static u => u.Id).ToListAsync(cancellationToken);
        return await WithEligibleAsync(ids, members, Permissions.Documents.View, cancellationToken);
    }

    /// <summary>
    /// Adds the people of other organizations who could be admitted to the members found (nobody admits themselves).
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="members">The members found among them.</param>
    /// <param name="permission">The permission the others need in an organization of theirs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Both.</returns>
    private async Task<IReadOnlySet<Guid>> WithEligibleAsync(List<Guid> ids, List<Guid> members, string permission, CancellationToken cancellationToken)
    {
        var rest = ids.Except(members).Where(id => id != currentUser.Id).ToList();
        var eligible = rest.Count == 0 ? [] : await participants.IsEligibleAsync(rest, permission, cancellationToken);
        return members.Concat(eligible).ToHashSet();
    }

    /// <summary>
    /// The name of whoever holds the signing turn.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name.</returns>
    private async Task<string> GetTurnHolderAsync(Document document, CancellationToken cancellationToken)
    {
        var holder = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == document.SigningTurnUserId, cancellationToken);
        return holder?.FullName ?? Texts.T("інший підписант");
    }
}
