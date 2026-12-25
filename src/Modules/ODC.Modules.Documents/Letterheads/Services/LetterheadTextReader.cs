using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Letterheads.Services;

/// <summary>
/// Gathers what the letterhead of a document's type prints around its text. An own field of the type with a known key wins
/// over what the cabinet finds itself.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs.</param>
/// <param name="positions">The positions of people.</param>
internal sealed class LetterheadTextReader(OrganizationDbContext db, Catalog catalog, PositionDirectory positions)
{
    /// <summary>
    /// The key of an own field with the place where a document is made.
    /// </summary>
    public const string PlaceKey = "place";

    /// <summary>
    /// The key of an own field with the addressee.
    /// </summary>
    public const string AddresseeKey = "addressee";

    /// <summary>
    /// The key of an own field with the number of the document a letter answers.
    /// </summary>
    public const string ReferenceNumberKey = "reference_number";

    /// <summary>
    /// The key of an own field with the date of the document a letter answers.
    /// </summary>
    public const string ReferenceDateKey = "reference_date";

    /// <summary>
    /// The key of an own field with the phone of who prepared the letter.
    /// </summary>
    public const string ExecutorPhoneKey = "executor_phone";

    /// <summary>
    /// What a letterhead prints whatever the document.
    /// </summary>
    /// <param name="letterhead">The letterhead.</param>
    /// <param name="organization">The name of the document's organization in the structure.</param>
    /// <param name="unit">The unit of the document (empty when that is the organization itself).</param>
    /// <param name="edrpou">The code of the organization.</param>
    /// <returns>The texts, with nothing of the document yet.</returns>
    public static LetterheadText Head(Letterhead letterhead, string organization, string unit, string? edrpou)
    {
        ArgumentNullException.ThrowIfNull(letterhead);
        var isLetter = letterhead.Kind == LetterheadKind.Letter;
        List<string?> details = [];
        if (isLetter)
        {
            var phone = letterhead.Phone is null ? null : $"тел. {letterhead.Phone}";
            var reach = string.Join(", ", new[] { phone, letterhead.Email, letterhead.Website }.Where(static t => t is not null));
            details = [letterhead.Address, reach.Length == 0 ? null : reach, edrpou is null ? null : $"код ЄДРПОУ {edrpou}"];
        }

        return new LetterheadText(
            letterhead.Layout,
            isLetter,
            letterhead.HigherBody ?? string.Empty,
            letterhead.FullName ?? organization,
            letterhead.ShortName ?? string.Empty,
            letterhead.UsesDocumentUnit ? unit : letterhead.Unit ?? string.Empty,
            string.Join('\n', details.Where(static d => d is not null)),
            letterhead.KindName ?? string.Empty,
            string.Empty,
            HasRegistration: false,
            HasHeading: false,
            [],
            null,
            [],
            string.Empty);
    }

    /// <summary>
    /// Reads what the letterhead of a document prints.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="known">What the document tells of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The texts, or <see langword="null"/> when the type has no letterhead.</returns>
    public async Task<LetterheadText?> ReadAsync(Document document, CompositionFacts known, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(known);
        var type = await db.DocumentTypes.AsNoTracking().FirstAsync(t => t.Id == document.DocumentTypeId, cancellationToken);
        if (type is not { LetterheadId: { } letterheadId, LetterheadRequisites: { } requisites })
        {
            return null;
        }

        var letterhead = await db.Letterheads.AsNoTracking().FirstAsync(l => l.Id == letterheadId, cancellationToken);
        var units = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var organization = units.OrganizationOf(document.OrganizationUnitId);
        var edrpou = await db.OrganizationUnits.AsNoTracking().Where(u => u.Id == organization).Select(static u => u.Edrpou).FirstOrDefaultAsync(cancellationToken);
        var unit = organization == document.OrganizationUnitId ? string.Empty : known.Values[TemplateFields.Unit];
        var head = Head(letterhead, known.Organization, unit, edrpou);
        return head with
        {
            Kind = letterhead.Kind == LetterheadKind.General ? requisites.KindName ?? string.Empty : head.Kind,
            Place = head.IsLetter ? string.Empty : Own(known, PlaceKey) ?? requisites.Place ?? string.Empty,
            HasRegistration = requisites.HasRegistration,
            HasHeading = requisites.HasHeading,
            Addressees = requisites.HasAddressee ? await ReadAddresseesAsync(document, known, cancellationToken) : [],
            Reference = head.IsLetter && requisites.HasReference ? await ReadReferenceAsync(document, known, cancellationToken) : null,
            Signers = requisites.HasSignature ? await ReadSignersAsync(document, cancellationToken) : [],
            Executor = head.IsLetter && requisites.HasExecutor ? await ReadExecutorAsync(document, known, cancellationToken) : string.Empty,
        };
    }

    /// <summary>
    /// The value of an own field.
    /// </summary>
    /// <param name="known">What the document tells of itself.</param>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the type has no such field or it is empty.</returns>
    private static string? Own(CompositionFacts known, string key) => known.Values.GetValueOrDefault(key) is { } value && !string.IsNullOrWhiteSpace(value) ? value : null;

    /// <summary>
    /// Reads whom the document is addressed to: the own field, else its counterparties with their addresses, never their codes.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="known">What the document tells of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The addressees.</returns>
    private async Task<List<string>> ReadAddresseesAsync(Document document, CompositionFacts known, CancellationToken cancellationToken)
    {
        if (Own(known, AddresseeKey) is { } typed)
        {
            return [typed];
        }

        var parties = await db.DocumentCounterparties.AsNoTracking()
            .Where(c => c.DocumentId == document.Id)
            .OrderBy(static c => c.Counterparty!.Name)
            .ThenBy(static c => c.CounterpartyId)
            .Select(static c => new { c.Counterparty!.Name, c.Counterparty.Address })
            .ToListAsync(cancellationToken);
        return parties.ConvertAll(static p => p.Address is null ? p.Name : $"{p.Name}\n{p.Address}");
    }

    /// <summary>
    /// Reads the document a letter answers: the own fields, else the first document it is linked to as an answer — the number
    /// and the date its sender gave it, or those of a document of the organization.
    /// </summary>
    /// <param name="document">The letter.</param>
    /// <param name="known">What it tells of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reference, with blanks for what is not known.</returns>
    private async Task<LetterheadReference> ReadReferenceAsync(Document document, CompositionFacts known, CancellationToken cancellationToken)
    {
        var number = Own(known, ReferenceNumberKey);
        var day = Own(known, ReferenceDateKey);
        if (number is not null || day is not null)
        {
            return new LetterheadReference(number ?? string.Empty, day ?? string.Empty);
        }

        var registrations = db.DocumentRegistrations.AsNoTracking();
        var answered = await db.DocumentLinks.AsNoTracking()
            .Where(l => l.FromId == document.Id && l.Kind == DocumentLinkKind.AnswerTo)
            .Join(registrations, static l => l.ToId, static r => r.DocumentId, static (l, r) => new { l.CreatedAt, l.Id, r.Flow, r.CorrespondentNumber, r.CorrespondentDate, r.Index, r.RegisteredOn })
            .OrderBy(static a => a.CreatedAt)
            .ThenBy(static a => a.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (answered is null)
        {
            return new LetterheadReference(string.Empty, string.Empty);
        }

        return answered.Flow == DocumentFlow.Incoming
            ? new LetterheadReference(answered.CorrespondentNumber ?? string.Empty, answered.CorrespondentDate is { } sent ? UkrainianDates.Short(sent) : string.Empty)
            : new LetterheadReference(answered.Index, UkrainianDates.Short(answered.RegisteredOn));
    }

    /// <summary>
    /// Reads the people of the route who sign, in its order.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signers.</returns>
    private async Task<List<LetterheadSigner>> ReadSignersAsync(Document document, CancellationToken cancellationToken)
    {
        var people = document.Signers.Where(static s => s.Role == ParticipantRole.Sign).OrderBy(static s => s.Order).Select(static s => s.UserId).ToList();
        var members = await db.Members.AsNoTracking().Where(m => people.Contains(m.Id)).ToDictionaryAsync(static m => m.Id, cancellationToken);
        var held = await positions.GetPrimaryAsync(people, cancellationToken);
        return people.FindAll(members.ContainsKey).ConvertAll(id => new LetterheadSigner(
            held.GetValueOrDefault(id) is { } position ? position.Title ?? position.RoleName : string.Empty,
            NameOf(members[id])));

        static string NameOf(Member member) => $"{member.FirstName} {member.LastName.ToUpperInvariant()}";
    }

    /// <summary>
    /// Reads who prepared the letter. The phone of the profile is not printed: it may be a private one.
    /// </summary>
    /// <param name="document">The letter.</param>
    /// <param name="known">What it tells of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name with the phone the author gave, if any.</returns>
    private async Task<string> ReadExecutorAsync(Document document, CompositionFacts known, CancellationToken cancellationToken)
    {
        var name = await db.Members.AsNoTracking()
            .Where(m => m.Id == document.AuthorId)
            .Select(static m => m.LastName + " " + m.FirstName)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
        return Own(known, ExecutorPhoneKey) is { } phone ? $"{name}\n{phone}" : name;
    }
}
