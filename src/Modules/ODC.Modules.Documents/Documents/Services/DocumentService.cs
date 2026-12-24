using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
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
/// <param name="audit">The audit logger.</param>
/// <param name="participants">Admits signers from other organizations.</param>
internal sealed class DocumentService(
    OrganizationDbContext db,
    Catalog catalog,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    DocumentVisibility visibility,
    IAuditLogger audit,
    ExternalParticipants participants)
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
    /// Finds who among the given people a route may name now: active members of the organization (with a position here)
    /// and people of other organizations who sign documents in their own (see <see cref="ExternalParticipants"/>;
    /// nobody is admitted by asking).
    /// </summary>
    /// <param name="signerIds">The people (distinct).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those a route may name.</returns>
    public async Task<IReadOnlySet<Guid>> GetPossibleSignersAsync(List<Guid> signerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signerIds);

        // A profile copy without a position here (a person who left, a platform administrator) is no member: such a person
        // signs only as anyone of another organization would.
        var members = await db.Members.Where(u => signerIds.Contains(u.Id) && u.IsActive && u.Positions.Any()).Select(static u => u.Id).ToListAsync(cancellationToken);
        var rest = signerIds.Except(members).Where(id => id != currentUser.Id).ToList();
        var eligible = rest.Count == 0 ? [] : await participants.IsEligibleAsync(rest, Permissions.Documents.Sign, cancellationToken);
        return members.Concat(eligible).ToHashSet();
    }

    /// <summary>
    /// Checks the signers of a route (<see cref="GetPossibleSignersAsync"/>).
    /// </summary>
    /// <param name="signerIds">The signers (distinct).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/> when every signer may sign.</returns>
    public async Task<Error?> CheckSignersAsync(List<Guid> signerIds, CancellationToken cancellationToken)
    {
        var possible = await GetPossibleSignersAsync(signerIds, cancellationToken);
        return possible.Count == signerIds.Count ? null : Error.Validation(Texts.T("Деяких підписантів заблоковано або вже немає в кабінеті. Приберіть їх із маршруту."));
    }

    /// <summary>
    /// Admits the signers of other organizations (their participation and profile copies), once the document passed its
    /// rules and right before it is saved with its signers told (<see cref="Document.IsSent"/>); a draft only gets the
    /// profile copies its route points at and lets nobody in (audit finding OBJ-09). Nobody admits themselves. Only signers whose admission to this route stands
    /// are admitted (again: a lost admission is repaired by the next save): a person who left the organization after
    /// the author put them on the route stays out (<see cref="DocumentSigner.AdmittedAt"/> not after
    /// <c>Member.LeftAt</c>, as <see cref="RouteParticipation"/> counts it), so saving a draft that still lists them
    /// lets nobody back in; only taking them off and putting them on again does (review R2-Q02).
    /// </summary>
    /// <param name="document">The document with its route set.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task AdmitSignersAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var signers = document.Signers.Where(s => s.UserId != currentUser.Id).ToList();
        var ids = signers.Select(static s => s.UserId).ToList();
        var left = await db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.LeftAt != null)
            .Select(static m => new { m.Id, m.LeftAt })
            .ToDictionaryAsync(static m => m.Id, static m => m.LeftAt!.Value, cancellationToken);
        var standing = signers.Where(s => !left.TryGetValue(s.UserId, out var departure) || departure < s.AdmittedAt).Select(static s => s.UserId).ToList();
        if (document.IsSent)
        {
            await participants.AdmitAsync(standing, Permissions.Documents.Sign, cancellationToken);
        }
        else
        {
            await participants.IntroduceAsync(standing, Permissions.Documents.Sign, cancellationToken);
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
    /// Loads a document as its author, applies a state transition and saves it.
    /// </summary>
    /// <param name="id">The document identifier.</param>
    /// <param name="mutation">The transition.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="check">What else must hold before the transition (<see langword="null"/> for nothing): returns the
    /// refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> UpdateAsAuthorAsync(Guid id, Action<Document> mutation, string auditAction, Func<Document, Task<Error?>>? check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.FirstOrDefaultSplitAsync(db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion), d => d.Id == id, cancellationToken);

        // A document the user cannot see does not exist for them (404 before 403, so nothing tells it apart).
        if (document is null || !await IsVisibleAsync(id, cancellationToken))
        {
            return NotFound();
        }

        if (document.AuthorId != me || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Цю дію може виконати лише автор документа."));
        }

        if (check is not null && await check(document) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            mutation(document);
            audit.Add(auditAction, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            if (document.IsSent)
            {
                await AdmitSignersAsync(document, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Loads a document as its author or a document manager (<see cref="MayManageAsync"/>), moves it to the archive or back
    /// and saves it.
    /// </summary>
    /// <param name="id">The document identifier.</param>
    /// <param name="mutation">The transition.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> UpdateAsManagerAsync(Guid id, Action<Document> mutation, string auditAction, CancellationToken cancellationToken)
    {
        if (currentUser.Id is null)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents.Include(static d => d.AnnulledSignatures).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await IsVisibleAsync(id, cancellationToken))
        {
            return NotFound();
        }

        if (!await MayManageAsync(document, cancellationToken))
        {
            return Error.Forbidden();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            mutation(document);
            audit.Add(auditAction, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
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
