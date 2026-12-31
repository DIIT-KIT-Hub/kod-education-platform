using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Services;

/// <summary>
/// What the changes of annexes share (scoped): only the author changes them, while the main document itself may be changed;
/// their files keep the rules of document files; their numbers go on from the main document's.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="numbers">The registration number generator.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentAnnexes(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IDocumentNumberGenerator numbers, TimeProvider timeProvider)
{
    /// <summary>
    /// The error of an annex the main document does not have.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Додаток не знайдено."));

    /// <summary>
    /// Checks an uploaded file by the rules of every document file: its type, size and first bytes.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The content type, or the refusal.</returns>
    public static async Task<Result<string>> CheckFileAsync(FileUpload file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (DocumentFileRules.ResolveDocumentType(file.FileName) is not { } contentType)
        {
            return Error.Validation(Texts.T("Цей тип файлу не підтримується."));
        }

        if (file.Length > DocumentFileRules.MaxDocumentSize)
        {
            return Error.Validation(Texts.T("Розмір файлу не може перевищувати {0} МБ.", DocumentFileRules.MaxDocumentSize / 1024 / 1024));
        }

        return await FileSignatures.MatchesAsync(file.Content, file.FileName, cancellationToken) ? contentType : FileSignatures.Mismatch(file.FileName);
    }

    /// <summary>
    /// Refuses to replace the file of an annex, or to take the annex off, once a journal holds the incoming document it was
    /// received with.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="annex">The annex.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> when the annex may change.</returns>
    public async Task<Error?> CheckReceivedAsync(Document main, Document annex, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(annex);
        return (await FindReceivedAsync(main, [annex], cancellationToken)).Count > 0
            ? Error.Validation(Texts.T("Додаток зареєстрованого вхідного документа не можна ні замінити, ні вилучити."))
            : null;
    }

    /// <summary>
    /// Finds the annexes an incoming document was received with, which stay as they are once a journal holds it. One added after
    /// the registration is the author's own: somebody else's scan put there by mistake must not stay until the case is destroyed
    /// (review R9-F02).
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="annexes">Annexes of it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those that stay.</returns>
    public async Task<IReadOnlySet<Guid>> FindReceivedAsync(Document main, IReadOnlyCollection<Document> annexes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(annexes);
        if (!main.KeepsReceivedFiles || annexes.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var registered = await db.DocumentRegistrations.AsNoTracking()
            .Where(r => r.DocumentId == main.Id)
            .Select(static r => (DateTimeOffset?)r.RegisteredAt)
            .FirstOrDefaultAsync(cancellationToken);
        return annexes.Where(a => registered is null || a.CreatedAt <= registered).Select(static a => a.Id).ToHashSet();
    }

    /// <summary>
    /// Finds a document whose annexes the current user may change now, with all of them.
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package (tracked), or the refusal.</returns>
    public async Task<Result<DocumentPackage>> FindToChangeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindPackageAsync(
            db.Documents
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures)
                .Include(static d => d.AnnulledSignatures)
                .Include(static d => d.SentVersion)
                .Include(static d => d.Counterparties)
                .Include(static d => d.Tags),
            id,
            cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var package = found.Value;
        if (package.Main.AuthorId != me || !currentUser.Has(Permissions.Documents.Create))
        {
            return Error.Forbidden(Texts.T("Змінювати документ може лише його автор."));
        }

        if (!package.Main.IsEditable)
        {
            return Error.Conflict(Texts.T("Змінювати можна лише чернетку або відхилений документ."));
        }

        return await desk.CheckNobodySignsAsync(package, me, timeProvider.GetUtcNow(), cancellationToken) is { } signing ? signing : package;
    }

    /// <summary>
    /// The number of the next annex: the main document's with a counter of its own (<c>2026/000123/1</c>). Numbers stay with
    /// their annexes, whatever order these take later, and one given once is not given again while a greater one stands. When
    /// it would be too long the annex takes the next number of its type.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="type">The type of the annex.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see langword="null"/> while the main document has none: the annexes get theirs with it.</returns>
    public async Task<string?> GetNextNumberAsync(Document main, DocumentType type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (main.RegistrationNumber is not { } mainNumber)
        {
            return null;
        }

        var prefix = $"{mainNumber}/";
        var taken = await db.Documents
            .AsNoTracking()
            .Where(d => d.RegistrationNumber!.StartsWith(prefix))
            .Select(static d => d.RegistrationNumber!)
            .ToListAsync(cancellationToken);
        var last = 0;
        foreach (var number in taken)
        {
            if (int.TryParse(number.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var counter) && counter < int.MaxValue)
            {
                last = Math.Max(last, counter);
            }
        }

        var next = prefix + (last + 1).ToString(CultureInfo.InvariantCulture);
        if (next.Length <= Document.RegistrationNumberMaxLength)
        {
            return next;
        }

        var unitCode = await db.OrganizationUnits.AsNoTracking().Where(u => u.Id == main.OrganizationUnitId).Select(static u => u.Code).FirstAsync(cancellationToken);
        return await numbers.GetNextAsync(type, unitCode, cancellationToken);
    }
}
