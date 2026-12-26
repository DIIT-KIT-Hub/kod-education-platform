using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Commands.AssignAppeal;
using ODC.Modules.Documents.Appeals.Commands.CloseAppeal;
using ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Queries.GetAppeal;
using ODC.Modules.Documents.Appeals.Queries.SearchAppeals;
using ODC.Modules.Documents.UnitTests.Registration;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The common steps of the tests of citizens' appeals: who registers, reads and carries them out, and the appeals themselves.
/// </summary>
public abstract class AppealTestBase : RegistrationTestBase
{
    /// <summary>
    /// The applicant of the appeals.
    /// </summary>
    protected const string Applicant = "Приклад Оксана Іванівна";

    /// <summary>
    /// The day the clock of the tests starts at, a Wednesday.
    /// </summary>
    protected static readonly DateOnly Today = new(2026, 10, 21);

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected AppealTestBase(PostgresDatabase database)
        : base(database)
    {
        var manage = RoleOf("appeals-manager", Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Appeals.Manage);
        var view = RoleOf("appeals-viewer", Permissions.Appeals.View);
        World.World.Master.SaveChanges();
        Manager = World.Person("appeals.a@example.com", "Мороз", "Марта", World.World.A, manage);
        ManagerHr = World.Person("appeals.hr@example.com", "Назаренко", "Назар", World.World.AHr, manage);
        ViewerA = World.Person("appeals.viewer.a@example.com", "Олійник", "Олег", World.World.A, view);
        ViewerHr = World.Person("appeals.viewer.hr@example.com", "Павленко", "Павло", World.World.AHr, view);
    }

    /// <summary>
    /// Gets who manages the appeals of organization A.
    /// </summary>
    private protected User Manager { get; }

    /// <summary>
    /// Gets who manages the appeals of the HR division alone.
    /// </summary>
    private protected User ManagerHr { get; }

    /// <summary>
    /// Gets who reads the appeals of organization A.
    /// </summary>
    private protected User ViewerA { get; }

    /// <summary>
    /// Gets who reads the appeals of the HR division alone.
    /// </summary>
    private protected User ViewerHr { get; }

    /// <summary>
    /// What a registrar writes about an appeal received today.
    /// </summary>
    /// <param name="unit">The unit that registers it.</param>
    /// <param name="executor">Its executor, if it is given to anybody.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The request.</returns>
    private protected static AppealRegistrationRequestDto Received(OrganizationUnit unit, User? executor = null, AppealKind kind = AppealKind.Statement)
        => new(
            Kind: kind,
            Way: AppealWay.Post,
            ReceivedOn: Today,
            ReceivedTime: null,
            IsSimple: null,
            IsUrgent: null,
            IsCollective: null,
            IsRepeated: null,
            IsAnonymous: null,
            ApplicantName: Applicant,
            ApplicantAddress: "м. Приклад, вул. Тестова, 1",
            ApplicantPhone: "+380000000000",
            ApplicantEmail: "applicant@example.com",
            SocialCategory: "Пенсіонер",
            ForwardedBy: null,
            ForwardedNumber: null,
            Subject: "Ремонт дороги",
            Summary: "Просить відремонтувати дорогу біля будинку",
            TopicId: null,
            RegistrationUnitId: unit.Id,
            ResponsibleUnitId: null,
            ExecutorId: executor?.Id,
            IsControlled: null);

    /// <summary>
    /// Registers an appeal.
    /// </summary>
    /// <param name="registrar">Who registers it.</param>
    /// <param name="request">What they write.</param>
    /// <returns>The appeal.</returns>
    private protected async Task<Guid> TakeAsync(User registrar, AppealRegistrationRequestDto request)
        => (await Member(registrar).SendAsync(new RegisterAppealCommand(request))).Ok();

    /// <summary>
    /// Reads the card of an appeal.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="id">The appeal.</param>
    /// <returns>The card.</returns>
    private protected async Task<AppealDto> CardAsync(User reader, Guid id) => (await Member(reader).SendAsync(new GetAppealQuery(id))).Ok();

    /// <summary>
    /// The appeals of a list.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="filter">The filter.</param>
    /// <returns>The rows.</returns>
    private protected async Task<IReadOnlyList<AppealListItemDto>> ListAsync(User reader, AppealSearchRequestDto filter)
        => (await Member(reader).SendAsync(new SearchAppealsQuery(filter))).Ok().Items;

    /// <summary>
    /// Gives an appeal to a unit and a person.
    /// </summary>
    /// <param name="actor">Who gives it.</param>
    /// <param name="id">The appeal.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="executor">The executor.</param>
    /// <returns>The result.</returns>
    private protected async Task<Result> AssignAsync(User actor, Guid id, OrganizationUnit unit, User? executor)
        => await Member(actor).SendAsync(new AssignAppealCommand(id, unit.Id, executor?.Id, false, null, await AppealRevisionAsync(id)));

    /// <summary>
    /// Closes an appeal answered without a document.
    /// </summary>
    /// <param name="actor">Who closes it.</param>
    /// <param name="id">The appeal.</param>
    /// <param name="answeredOn">The day of the answer.</param>
    /// <returns>The result.</returns>
    private protected async Task<Result> CloseAsync(User actor, Guid id, DateOnly? answeredOn)
        => await Member(actor).SendAsync(new CloseAppealCommand(id, AppealOutcome.Satisfied, answeredOn, "Відповідь надіслано поштою", await AppealRevisionAsync(id)));

    /// <summary>
    /// The revision of an appeal.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <returns>The revision.</returns>
    private protected async Task<int> AppealRevisionAsync(Guid id)
    {
        await using var db = World.OpenContext();
        return await db.Appeals.AsNoTracking().Where(a => a.Id == id).Select(static a => a.Revision).SingleAsync(Token);
    }

    /// <summary>
    /// Adds a role.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The role, not saved yet.</returns>
    private Role RoleOf(string code, params string[] permissions)
    {
        var role = new Role(code, code, null, isSystem: false);
        role.SetPermissions(permissions);
        World.World.Master.Roles.Add(role);
        return role;
    }
}
