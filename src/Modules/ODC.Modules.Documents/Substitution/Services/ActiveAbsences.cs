using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// Who acts for whom on a day, and which steps of routes that opens to a substitute. These queries are the whole reach of
/// a substitute: nothing else of the absent person — their documents, drafts, chats or files — is theirs.
/// </summary>
internal static class ActiveAbsences
{
    /// <summary>
    /// The absences of a day whose person and substitute both still work here.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="day">The day, in Kyiv time.</param>
    /// <returns>The absences.</returns>
    public static IQueryable<MemberAbsence> On(OrganizationDbContext db, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(db);
        var members = db.Members;
        return db.MemberAbsences.AsNoTracking()
            .Where(a => a.EndedAt == null && a.StartsOn <= day && a.EndsOn >= day)
            .Where(a => members.Any(m => m.Id == a.MemberId && m.IsActive && m.Positions.Any())
                && members.Any(m => m.Id == a.SubstituteId && m.IsActive && m.Positions.Any()));
    }

    /// <summary>
    /// The steps documents wait for now: undecided, on the first stage of a sent route that still waits for anybody. A document
    /// that stands still until the rest of its package comes to the same stage waits for nobody.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <returns>The steps.</returns>
    public static IQueryable<DocumentSigner> AwaitedSteps(OrganizationDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var documents = db.Documents;
        var steps = db.DocumentSigners;
        var addresses = db.DocumentRouteAddresses;
        return steps.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.Role != ParticipantRole.Inform)
            .Where(s => documents.Any(d => d.Id == s.DocumentId && d.Status == DocumentStatus.InSigning && !d.WaitsForPackage))
            .Where(s => !steps.Any(o => o.DocumentId == s.DocumentId && o.Status == SignerStatus.Pending && o.Role != ParticipantRole.Inform && o.Stage < s.Stage))
            .Where(s => !addresses.Any(a => a.DocumentId == s.DocumentId && a.ResolvedAt == null && a.Role != ParticipantRole.Inform && a.Stage < s.Stage));
    }

    /// <summary>
    /// The steps a person may see as a substitute: those that wait now for somebody they stand in for today, and those
    /// they decided, for as long as the participant themselves sees the document. A document with annexes is one task: its
    /// other documents open with it, those the participant sees. Every part begins with what is the substitute's own, so
    /// nothing is worked out for the steps of everybody.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The substitute.</param>
    /// <param name="day">Today, in Kyiv time.</param>
    /// <returns>The steps (of other people).</returns>
    public static IQueryable<DocumentSigner> StepsOf(OrganizationDbContext db, Guid userId, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(db);
        var documents = db.Documents;
        var steps = db.DocumentSigners.AsNoTracking();
        var absent = On(db, day).Where(a => a.SubstituteId == userId).Select(static a => a.MemberId);
        var awaited = AwaitedSteps(db).Where(s => absent.Contains(s.UserId)).Select(static s => s.Id);

        // Where the substitute left a trace: only the steps of these documents are asked whether they decided them.
        var touched = steps.Where(s => s.ActedById == userId).Select(static s => s.DocumentId)
            .Union(db.DocumentSignatures.Where(x => x.UserId == userId && x.ActedForUserId != null).Select(static x => x.DocumentId))
            .Union(db.AnnulledSignatures.Where(x => x.UserId == userId && x.ActedForUserId != null).Select(static x => x.DocumentId))
            .Union(db.Set<DocumentRefusal>().Where(x => x.UserId == userId && x.ActedForUserId != null).Select(static x => x.DocumentId));
        var decided = DocumentVisibility.SentRoutes(db)
            .Where(s => touched.Contains(s.DocumentId))
            .Where(s => (s.ActedById == userId && s.Status != SignerStatus.Superseded)
                || documents.Any(d => d.Id == s.DocumentId
                    && (d.Signatures.Any(x => x.UserId == userId && x.ActedForUserId == s.UserId)
                        || d.AnnulledSignatures.Any(x => x.UserId == userId && x.ActedForUserId == s.UserId && x.AnnulledAt >= s.AdmittedAt)
                        || d.Refusals.Any(x => x.UserId == userId && x.ActedForUserId == s.UserId && x.RefusedAt >= s.AdmittedAt))))
            .Select(static s => s.Id);
        var acting = awaited.Union(decided);

        // The rest of the package: its main document and its annexes, found by their keys from the few documents above.
        var packages = steps
            .Where(s => acting.Contains(s.Id))
            .Join(documents.Where(static d => d.PackageId != null || d.AnnexCount > 0), static s => s.DocumentId, static d => d.Id, static (s, d) => new { s.UserId, MainId = d.PackageId ?? d.Id });
        var mains = packages.Join(documents.Where(static d => d.PackageId == null), static p => p.MainId, static d => d.Id, static (p, d) => new { p.UserId, DocumentId = d.Id });
        var annexes = packages.Join(documents, static p => (Guid?)p.MainId, static d => d.PackageId, static (p, d) => new { p.UserId, DocumentId = d.Id });
        var together = mains.Union(annexes)
            .Join(DocumentVisibility.SentRoutes(db), static p => new { p.DocumentId, p.UserId }, static s => new { s.DocumentId, s.UserId }, static (p, s) => s.Id);
        var opened = acting.Union(together);
        return steps.Where(s => opened.Contains(s.Id));
    }
}
