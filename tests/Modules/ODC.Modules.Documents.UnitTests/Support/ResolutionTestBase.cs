using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Commands.AcceptReport;
using ODC.Modules.Documents.Resolutions.Commands.CreateResolution;
using ODC.Modules.Documents.Resolutions.Commands.DelegateResolution;
using ODC.Modules.Documents.Resolutions.Commands.ReportResolution;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The base of the tests of resolutions: a head who may write them, and the usual steps.
/// </summary>
public abstract class ResolutionTestBase : DocumentCardTestBase
{
    /// <summary>
    /// Today in Kyiv time on the clock of the world.
    /// </summary>
    protected static readonly DateOnly Today = new(2026, 10, 21);

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionTestBase"/> class.
    /// </summary>
    /// <param name="database">The PostgreSQL test database of the class.</param>
    private protected ResolutionTestBase(PostgresDatabase database)
        : base(database)
    {
        var role = new Role("head", "Керівник", null, isSystem: false);
        role.SetPermissions([Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.Resolve, Permissions.Documents.Control]);
        World.World.Master.Roles.Add(role);
        World.World.Master.SaveChanges();
        Head = World.Person("head.a@example.com", "Мороз", "Микола", World.World.A, role);
    }

    /// <summary>
    /// Gets the head of organization A: they see its documents, write resolutions and watch the control board.
    /// </summary>
    private protected User Head { get; }

    /// <summary>
    /// A person with the responsible part.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The part.</returns>
    private protected static ResolutionPerson Leads(User user) => new(user.Id, ResolutionPart.Responsible);

    /// <summary>
    /// A person who helps.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The part.</returns>
    private protected static ResolutionPerson Helps(User user) => new(user.Id, ResolutionPart.CoExecutor);

    /// <summary>
    /// A person who is only told.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The part.</returns>
    private protected static ResolutionPerson Told(User user) => new(user.Id, ResolutionPart.ForInformation);

    /// <summary>
    /// Tries to write a resolution on a document.
    /// </summary>
    /// <param name="author">Who writes it.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="dueOn">Its last day.</param>
    /// <param name="people">Its people.</param>
    /// <returns>The outcome.</returns>
    private protected Task<Result<Guid>> WriteAsync(User author, Guid documentId, DateOnly? dueOn, params ResolutionPerson[] people)
        => Member(author).SendAsync(new CreateResolutionCommand(documentId, new ResolutionDraft("Підготувати відповідь", dueOn, true, people)));

    /// <summary>
    /// Tries to hand a part of a resolution on.
    /// </summary>
    /// <param name="author">Who hands it on.</param>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="dueOn">The last day of the part.</param>
    /// <param name="people">Its people.</param>
    /// <returns>The outcome.</returns>
    private protected Task<Result<Guid>> DelegateAsync(User author, Guid resolutionId, DateOnly? dueOn, params ResolutionPerson[] people)
        => Member(author).SendAsync(new DelegateResolutionCommand(resolutionId, new ResolutionDraft("Зібрати дані", dueOn, false, people)));

    /// <summary>
    /// Tries to give a report.
    /// </summary>
    /// <param name="actor">Who gives it.</param>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="assignee">Whose report it is (the actor's own without one).</param>
    /// <param name="answers">The documents that answer it.</param>
    /// <returns>The outcome.</returns>
    private protected async Task<Result> ReportAsync(User actor, Guid resolutionId, User? assignee = null, params Guid[] answers)
        => await Member(actor).SendAsync(new ReportResolutionCommand(resolutionId, (assignee ?? actor).Id, "Відповідь надіслано", answers, await ResolutionRevisionAsync(resolutionId)));

    /// <summary>
    /// Tries to accept a report.
    /// </summary>
    /// <param name="actor">Who accepts it.</param>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="assignee">Whose report it is.</param>
    /// <returns>The outcome.</returns>
    private protected async Task<Result> AcceptAsync(User actor, Guid resolutionId, User assignee)
        => await Member(actor).SendAsync(new AcceptReportCommand(resolutionId, assignee.Id, await ResolutionRevisionAsync(resolutionId)));

    /// <summary>
    /// The resolutions of a document as a person reads them.
    /// </summary>
    /// <param name="reader">The person.</param>
    /// <param name="documentId">The document.</param>
    /// <returns>The section of the card.</returns>
    private protected async Task<DocumentResolutionsDto> SectionAsync(User reader, Guid documentId)
        => (await Member(reader).SendAsync(new GetDocumentResolutionsQuery(documentId))).Ok();

    /// <summary>
    /// The number of changes a resolution had, as the page a person looks at would hold it.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <returns>The number.</returns>
    private protected async Task<int> ResolutionRevisionAsync(Guid resolutionId)
    {
        await using var db = World.OpenContext();
        return await db.Resolutions.AsNoTracking().Where(r => r.Id == resolutionId).Select(static r => r.Revision).SingleAsync(Token);
    }
}
