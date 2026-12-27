using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Finds the other side of a document in the directory by the codes and the names of its text. The organization itself is
/// left out; nobody is ever added to the directory.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Whether the user keeps the directory.</param>
internal sealed class CounterpartyMatcher(OrganizationDbContext db, ICurrentUser currentUser, CounterpartyDesk desk)
{
    /// <summary>
    /// How many codes, and how many names, of one text are looked up.
    /// </summary>
    private const int MaxLookups = 20;

    /// <summary>
    /// How many similar names of the directory one name brings.
    /// </summary>
    private const int MaxSimilar = 3;

    /// <summary>
    /// The least letters of a name that is looked up.
    /// </summary>
    private const int LeastLetters = 3;

    /// <summary>
    /// Finds the counterparties of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Records of the directory, names that are not in it and their codes.</returns>
    public async Task<IReadOnlyList<Finding>> FindAsync(CaptureText text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        var units = await db.OrganizationUnits.AsNoTracking()
            .Where(static u => u.Edrpou != null || u.ParentId == null)
            .Select(static u => new { u.Name, u.Edrpou })
            .ToListAsync(cancellationToken);
        var ownCodes = units.Select(static u => u.Edrpou).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var ownNames = units.ConvertAll(static u => CaptureText.Normalize(u.Name));
        var codes = PartyFinder.FindCodes(text).Where(c => c.IsPersonal || !ownCodes.Contains(c.Code)).Take(MaxLookups).ToList();
        var names = PartyFinder.FindNames(text)
            .Where(n => n.Name.Length >= LeastLetters && !ownNames.Exists(o => CaptureText.Holds(o, CaptureText.Normalize(n.Name))))
            .DistinctBy(static n => CaptureText.Normalize(n.Name), StringComparer.Ordinal)
            .Take(MaxLookups)
            .ToList();

        var found = await FindByCodeAsync(codes, cancellationToken);
        if (!found.Exists(static f => f.CounterpartyId is not null))
        {
            found.AddRange(await FindByNameAsync(names, cancellationToken));
        }

        return
        [
            .. Findings.Settle(found.Where(static f => f.Field == CapturedField.Counterparty), isSingle: false),
            .. Findings.Settle(found.Where(static f => f.Field == CapturedField.CounterpartyCode), isSingle: false),
        ];
    }

    /// <summary>
    /// Whether the current user may choose from the directory at all.
    /// </summary>
    /// <returns>Whether they may.</returns>
    private bool ReadsDirectory() => desk.KeepsDirectory || currentUser.Has(Permissions.Documents.Create) || currentUser.Has(Permissions.Documents.Register);

    /// <summary>
    /// Looks the codes up. A taxpayer number only for whoever is shown them whole: for anybody else the answer would tell
    /// whose a guessed number is.
    /// </summary>
    /// <param name="codes">The codes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The records, and the named codes that have none.</returns>
    private async Task<List<Finding>> FindByCodeAsync(List<FoundCode> codes, CancellationToken cancellationToken)
    {
        var keeps = desk.KeepsDirectory;
        var entities = codes.Where(static c => !c.IsPersonal).Select(static c => c.Code).Distinct(StringComparer.Ordinal).ToList();
        var people = keeps ? codes.Where(static c => c.IsPersonal).Select(static c => c.Code).Distinct(StringComparer.Ordinal).ToList() : [];
        var records = !ReadsDirectory() || entities.Count + people.Count == 0
            ? []
            : await db.Counterparties.AsNoTracking()
                .Where(c => c.IsActive && ((c.Edrpou != null && entities.Contains(c.Edrpou)) || (c.TaxNumber != null && people.Contains(c.TaxNumber))))
                .Select(static c => new { c.Id, c.Name, Code = c.Edrpou ?? c.TaxNumber })
                .ToListAsync(cancellationToken);
        var found = new List<Finding>();
        foreach (var code in codes)
        {
            var rank = code.HasRole ? 0 : 1;
            List<CaptureReason> reasons = [CaptureReason.CheckDigit];
            if (code.IsNamed)
            {
                reasons.Add(CaptureReason.NextToLabel);
            }

            if (code.HasRole)
            {
                reasons.Add(CaptureReason.NextToRole);
            }

            if (records.Find(r => r.Code == code.Code) is { } record)
            {
                found.Add(new Finding(CapturedField.Counterparty, record.Name, CaptureLevel.Reliable, rank, [.. reasons, CaptureReason.InDirectory], code.Line, code.Start, code.Code.Length) { CounterpartyId = record.Id });
            }
            else if (code.IsNamed)
            {
                var kind = code.IsPersonal ? CounterpartyKind.Individual : CounterpartyKind.LegalEntity;
                found.Add(new Finding(CapturedField.CounterpartyCode, CounterpartyCodes.Show(kind, code.Code, keeps) ?? string.Empty, CaptureLevel.Reliable, rank, reasons, code.Line, code.Start, code.Code.Length));
            }
        }

        return found;
    }

    /// <summary>
    /// Looks similar names up; a name the directory does not have is proposed as it is written.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The records and the names.</returns>
    private async Task<List<Finding>> FindByNameAsync(List<FoundName> names, CancellationToken cancellationToken)
    {
        var reads = ReadsDirectory();
        var found = new List<Finding>();
        foreach (var name in names)
        {
            var wanted = name.Name;
            var similar = !reads
                ? []
                : await db.Counterparties.AsNoTracking()
                    .Where(c => c.IsActive && EF.Functions.TrigramsAreWordSimilar(wanted, c.SearchText))
                    .OrderByDescending(c => EF.Functions.TrigramsWordSimilarity(wanted, c.SearchText))
                    .ThenBy(static c => c.Name)
                    .Take(MaxSimilar)
                    .Select(static c => new { c.Id, c.Name })
                    .ToListAsync(cancellationToken);
            var rank = name.HasRole ? 0 : 1;
            IReadOnlyList<CaptureReason> role = name.HasRole ? [CaptureReason.NextToRole] : [];
            found.AddRange(similar.Select((c, index) => new Finding(
                CapturedField.Counterparty,
                c.Name,
                CaptureLevel.Check,
                rank + (index * 2),
                [CaptureReason.SimilarName, .. role],
                name.Line,
                name.Start,
                name.Whole.Length) { CounterpartyId = c.Id }));
            if (similar.Count == 0)
            {
                found.Add(new Finding(
                    CapturedField.Counterparty,
                    name.Whole,
                    name.HasRole ? CaptureLevel.Check : CaptureLevel.Possible,
                    rank,
                    [CaptureReason.AfterLegalForm, .. role],
                    name.Line,
                    name.Start,
                    name.Whole.Length));
            }
        }

        return found;
    }
}
