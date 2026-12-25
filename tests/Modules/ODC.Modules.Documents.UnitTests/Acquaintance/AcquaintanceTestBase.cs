using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Acquaintance;

/// <summary>
/// The support of the tests of the acquaintance: a completed document and a round over it.
/// </summary>
public abstract class AcquaintanceTestBase : DocumentCardTestBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected AcquaintanceTestBase(PostgresDatabase database)
        : base(database)
    {
        Laboratory = new OrganizationUnit("A-LAB", "Лабораторія", World.World.DivisionType.Id, World.World.A.Id);
        Workshop = new OrganizationUnit("A-LAB-1", "Майстерня", World.World.DivisionType.Id, Laboratory.Id);
        World.Db.OrganizationUnits.AddRange(Laboratory, Workshop);
        LabReader = World.Person("lab.reader@example.com", "Марченко", "Марко", Laboratory, World.Reader, save: false);
        LabClerk = World.Person("lab.clerk@example.com", "Назаренко", "Надія", Laboratory, World.Clerk, save: false);
        LabOutsider = World.Person("lab.outsider@example.com", "Олійник", "Олег", Laboratory, World.Outsider, save: false);
        WorkshopReader = World.Person("workshop.reader@example.com", "Павленко", "Павло", Workshop, World.Reader, save: false);
        World.Db.SaveChanges();
        World.World.Master.SaveChanges();
    }

    /// <summary>
    /// Gets the digest of the file the documents of the tests have.
    /// </summary>
    protected static string Sha256 { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("%PDF-1.4 document")));

    /// <summary>Gets a unit of organization A that only these tests have people in.</summary>
    private protected OrganizationUnit Laboratory { get; }

    /// <summary>Gets a unit inside the laboratory.</summary>
    private protected OrganizationUnit Workshop { get; }

    /// <summary>Gets a reader of the laboratory.</summary>
    private protected User LabReader { get; }

    /// <summary>Gets a clerk of the laboratory.</summary>
    private protected User LabClerk { get; }

    /// <summary>Gets a person of the laboratory who may not open documents.</summary>
    private protected User LabOutsider { get; }

    /// <summary>Gets a reader of the workshop.</summary>
    private protected User WorkshopReader { get; }

    /// <summary>
    /// A person among the recipients.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The choice.</returns>
    private protected static RecipientChoice Named(User user) => new(AcquaintanceSourceKind.Person, user.Id, null, false);

    /// <summary>
    /// A unit among the recipients.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="withSubUnits">Whether the units inside it count too.</param>
    /// <returns>The choice.</returns>
    private protected static RecipientChoice Unit(Guid unitId, bool withSubUnits = false) => new(AcquaintanceSourceKind.Unit, unitId, null, withSubUnits);

    /// <summary>
    /// Registers a document of author A in the HR unit and has it approved.
    /// </summary>
    /// <returns>The document.</returns>
    private protected async Task<Guid> CompleteAsync()
    {
        var stage = RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve));
        var id = (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, [stage], Cades, true, Upload()))).Ok();
        var sent = (await GetAsync(World.SignerA, id)).SubmittedAt!.Value;
        var approved = await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, sent, null));
        Assert.True(approved.IsSuccess, approved.Error?.Message);
        return id;
    }

    /// <summary>
    /// Asks the author to begin a round.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="recipients">The people.</param>
    /// <param name="dueDay">The last day.</param>
    /// <param name="requiresSignature">Whether they sign.</param>
    /// <returns>The answer.</returns>
    private protected Task<Result<Guid>> AskAsync(Guid documentId, RecipientChoice[] recipients, DateOnly? dueDay = null, bool requiresSignature = false)
        => Member(World.AuthorA).SendAsync(new StartAcquaintanceCommand(documentId, recipients, dueDay, null, requiresSignature));

    /// <summary>
    /// Acknowledges the document.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="sha256">The digest they were shown; the current one by default.</param>
    /// <returns>The answer.</returns>
    private protected Task<Result> ConfirmAsync(User user, Guid documentId, Guid roundId, string? sha256 = null)
        => Member(user).SendAsync(new ConfirmAcquaintanceCommand(documentId, roundId, sha256 ?? Sha256));

    /// <summary>
    /// The people of a round.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <returns>Their entries.</returns>
    private protected async Task<List<AcquaintanceEntry>> EntriesAsync(Guid roundId)
    {
        await using var db = World.OpenContext();
        return await db.AcquaintanceEntries.AsNoTracking().Include(static e => e.Signature).Where(e => e.RoundId == roundId).ToListAsync(Token);
    }

    /// <summary>
    /// Whether a person may open the document.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="documentId">The document.</param>
    /// <returns><see langword="true"/> when they see it.</returns>
    private protected async Task<bool> SeesAsync(User user, Guid documentId)
        => (await Member(user).SendAsync(new GetDocumentQuery(documentId))).IsSuccess;
}
