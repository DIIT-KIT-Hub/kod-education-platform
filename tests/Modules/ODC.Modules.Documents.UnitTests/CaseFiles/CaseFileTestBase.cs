using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.FileDocument;
using ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The support of the tests of cases: the people who keep them and decide on their destruction, and the steps of a case.
/// </summary>
public abstract class CaseFileTestBase : DocumentCardTestBase
{
    /// <summary>
    /// The year of the tests' nomenclature (<see cref="DocumentWorld.Start"/>).
    /// </summary>
    protected const int Year = 2026;

    /// <summary>
    /// The number of the first act of destruction, prepared after <see cref="PassRetention"/>.
    /// </summary>
    protected const string FirstAct = "2028/1";

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseFileTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected CaseFileTestBase(PostgresDatabase database)
        : base(database)
    {
        KeeperRole = AddRole("case-keeper", Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.KeepCaseFiles);
        HeadRole = AddRole("case-head", Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy);
        Keeper = World.Person("keeper.a@example.com", "Мороз", "Марія", World.World.A, KeeperRole);
        Expert = World.Person("expert.a@example.com", "Ніколенко", "Ніна", World.World.A, KeeperRole);
        Head = World.Person("head.a@example.com", "Олійник", "Олег", World.World.A, HeadRole);
    }

    /// <summary>Gets the role that keeps the cases of its organization.</summary>
    private protected Role KeeperRole { get; }

    /// <summary>Gets the role that keeps the cases and decides on their destruction.</summary>
    private protected Role HeadRole { get; }

    /// <summary>Gets the person who keeps the cases and prepares the acts.</summary>
    private protected User Keeper { get; }

    /// <summary>Gets the person who approves the acts as the expert commission.</summary>
    private protected User Expert { get; }

    /// <summary>Gets the person who approves the acts as the head.</summary>
    private protected User Head { get; }

    /// <summary>
    /// The particulars of a case of organization A, kept for a year unless told otherwise.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="kind">The kind of the retention.</param>
    /// <param name="years">The years, for a retention in years.</param>
    /// <returns>The particulars.</returns>
    private protected CaseFileDetails Details(string index = "01-05", CaseRetentionKind kind = CaseRetentionKind.Years, int? years = 1)
        => new(index, "Накази з основної діяльності", World.World.A.Id, new CaseRetention(kind, years), "ст. 16-а", null);

    /// <summary>
    /// Adds a role to the catalog.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The role.</returns>
    private protected Role AddRole(string code, params string[] permissions)
    {
        var role = new Role(code, code, null, isSystem: false);
        role.SetPermissions(permissions);
        World.World.Master.Roles.Add(role);
        World.World.Master.SaveChanges();
        return role;
    }

    /// <summary>
    /// Creates a case.
    /// </summary>
    /// <param name="details">The particulars (<see cref="Details"/> by default).</param>
    /// <returns>The case.</returns>
    private protected async Task<Guid> OpenCaseAsync(CaseFileDetails? details = null)
        => (await Member(Keeper).SendAsync(new CreateCaseFileCommand(Year, details ?? Details()))).Ok();

    /// <summary>
    /// Registers a document and has it signed.
    /// </summary>
    /// <returns>The document.</returns>
    private protected async Task<Guid> SignedAsync()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        _ = (await SignAsync(World.SignerA, id)).Ok();
        return id;
    }

    /// <summary>
    /// Puts a document into a case.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="caseFile">The case.</param>
    /// <returns>A task.</returns>
    private protected async Task FileAsync(Guid document, Guid caseFile)
    {
        var filed = await Member(Keeper).SendAsync(new FileDocumentCommand(document, caseFile));
        Assert.True(filed.IsSuccess, filed.Error?.Message);
    }

    /// <summary>
    /// Closes a case.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <returns>A task.</returns>
    private protected async Task CloseAsync(Guid caseFile)
    {
        var closed = await Member(Keeper).SendAsync(new CloseCaseFileCommand(caseFile));
        Assert.True(closed.IsSuccess, closed.Error?.Message);
    }

    /// <summary>
    /// Moves the clock past the retention of a case closed in <see cref="Year"/> and kept for a year.
    /// </summary>
    private protected void PassRetention() => World.Clock.Now = new DateTimeOffset(Year + 2, 1, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A closed case with signed documents whose retention is over.
    /// </summary>
    /// <param name="count">How many documents it holds.</param>
    /// <returns>The case and its documents.</returns>
    private protected async Task<(Guid CaseFile, List<Guid> Documents)> ExpiredAsync(int count = 1)
    {
        var caseFile = await OpenCaseAsync();
        List<Guid> documents = [];
        for (var number = 0; number < count; number++)
        {
            var id = await SignedAsync();
            await FileAsync(id, caseFile);
            documents.Add(id);
        }

        await CloseAsync(caseFile);
        PassRetention();
        return (caseFile, documents);
    }

    /// <summary>
    /// Prepares an act for cases as the keeper.
    /// </summary>
    /// <param name="cases">The cases.</param>
    /// <returns>The act.</returns>
    private protected async Task<Guid> PrepareAsync(params Guid[] cases)
        => (await Member(Keeper).SendAsync(new PrepareDestructionActCommand(cases, null))).Ok();

    /// <summary>
    /// Approves an act as the expert commission and as the head.
    /// </summary>
    /// <param name="act">The act.</param>
    /// <returns>A task.</returns>
    private protected async Task ApproveAsync(Guid act)
    {
        var expert = await Member(Expert).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Expert));
        Assert.True(expert.IsSuccess, expert.Error?.Message);
        var head = await Member(Head).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head));
        Assert.True(head.IsSuccess, head.Error?.Message);
    }

    /// <summary>
    /// Prepares, approves and begins an act.
    /// </summary>
    /// <param name="cases">The cases.</param>
    /// <returns>The act.</returns>
    private protected async Task<Guid> BeginAsync(params Guid[] cases)
    {
        var act = await PrepareAsync(cases);
        await ApproveAsync(act);
        var begun = await Member(Keeper).SendAsync(new ExecuteDestructionActCommand(act, FirstAct));
        Assert.True(begun.IsSuccess, begun.Error?.Message);
        return act;
    }

    /// <summary>
    /// One round of the background destruction.
    /// </summary>
    /// <returns>How many documents it destroyed.</returns>
    private protected Task<int> DestroyAsync() => Member(Keeper).Get<DocumentDestruction>().RunAsync(Token);

    /// <summary>
    /// Reads a case as the database has it.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <returns>The case.</returns>
    private protected Task<CaseFile> CaseAsync(Guid id) => Dated.CaseFiles.AsNoTracking().SingleAsync(c => c.Id == id, Token);

    /// <summary>
    /// Finds where the file of a document is stored.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The storage key.</returns>
    private protected Task<string> KeyAsync(Guid id)
        => Dated.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => d.File.StorageKey).SingleAsync(Token);
}
