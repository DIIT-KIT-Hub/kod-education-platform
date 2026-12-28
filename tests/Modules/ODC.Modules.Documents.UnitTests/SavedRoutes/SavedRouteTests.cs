using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.SavedRoutes;

/// <summary>
/// The saved signing routes through the real pipeline: what is kept, whose a route is, sharing, names, limits and the
/// people of a route as they are now.
/// </summary>
/// <param name="database">The test database.</param>
public sealed class SavedRouteTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The signature left to the file of each document.
    /// </summary>
    private static readonly SignatureChoiceDto ByFile = new(null, null, null);

    /// <summary>
    /// A route keeps its people in order, the mode and the signature, and is audited by its name.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ARouteIsKeptAsItWasMade()
    {
        var id = (await World.As(World.AuthorA).SendAsync(Create("Накази", World.SignerA2, World.SignerA) with { Signature = Cades })).Ok();

        var route = Assert.Single(await ListAsync(World.AuthorA));
        Assert.Equal((id, "Накази", false, 2, true), (route.Id, route.Name, route.IsShared, route.Stages.Count, route.CanEdit));
        Assert.Equal(new SignatureProfileDto(SignatureFormat.CAdES, SignaturePackaging.Detached, SignatureChain.DefaultLevelOf(SignatureFormat.CAdES)), route.Signature);
        Assert.Equal([World.SignerA2.Id, World.SignerA.Id], People(route).Select(static s => s.Id));
        Assert.All(People(route), static s => Assert.True(s.CanTakePart));
        Assert.Equal((World.SignerA2.FullName, World.SignerA2.Email), (People(route)[0].FullName, People(route)[0].Email));
        Assert.False(string.IsNullOrEmpty(People(route)[0].Position));
        Assert.Contains((AuditActions.SavedRouteCreated, nameof(SavedRoute), id.ToString(), "«Накази»"), World.Audit.Entries);
    }

    /// <summary>
    /// A route for recipients in the EU stays one.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ARouteForTheEuIsKept()
    {
        var signature = new SignatureChoiceDto(SignatureFormat.PAdES, null, "B-LTA", true);
        (await World.As(World.AuthorA).SendAsync(Create("Договори", World.SignerA) with { Signature = signature })).Ok();

        Assert.Equal(new SignatureProfileDto(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA", International: true), Assert.Single(await ListAsync(World.AuthorA)).Signature);
    }

    /// <summary>
    /// A change replaces the whole route: name, order of the same people, mode and signature.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task AChangeReplacesTheRoute()
    {
        var author = World.As(World.AuthorA);
        var id = (await author.SendAsync(Create("Накази", World.SignerA, World.SignerA2) with { Signature = Cades })).Ok();

        Assert.Null((await author.SendAsync(Update(id, "Довідки", World.SignerS, World.SignerA2, World.SignerA) with { Stages = RouteOf.Parallel(World.SignerS.Id, World.SignerA2.Id, World.SignerA.Id) })).Error);

        var route = Assert.Single(await ListAsync(World.AuthorA));
        Assert.Equal(("Довідки", 1), (route.Name, route.Stages.Count));
        Assert.Null(route.Signature);
        Assert.Equal([World.SignerS.Id, World.SignerA2.Id, World.SignerA.Id], People(route).Select(static s => s.Id));
        Assert.Contains((AuditActions.SavedRouteUpdated, nameof(SavedRoute), id.ToString(), "«Довідки»"), World.Audit.Entries);

        Assert.Null((await author.SendAsync(new DeleteSavedRouteCommand(id))).Error);
        Assert.Empty(await ListAsync(World.AuthorA));
        Assert.Empty(await World.Db.Set<SavedRouteSigner>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Contains((AuditActions.SavedRouteDeleted, nameof(SavedRoute), id.ToString(), "«Довідки»"), World.Audit.Entries);
    }

    /// <summary>
    /// A personal route is its owner's alone: whoever manages documents neither sees nor changes it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task APersonalRouteIsItsOwnersAlone()
    {
        var id = (await World.As(World.AuthorA).SendAsync(Create("Моє", World.SignerA))).Ok();

        foreach (var other in new[] { World.SignerA, World.RegistrarA })
        {
            Assert.Empty(await ListAsync(other));
            Assert.Equal(ErrorType.NotFound, (await World.As(other).SendAsync(Update(id, "Чуже", World.SignerA))).Failure());
            Assert.Equal(ErrorType.NotFound, (await World.As(other).SendAsync(new DeleteSavedRouteCommand(id))).Failure());
        }

        Assert.Equal("Моє", Assert.Single(await ListAsync(World.AuthorA)).Name);
    }

    /// <summary>
    /// A shared route is used by every author and made, changed and deleted only by whoever keeps the base routes; without
    /// <c>documents.create</c> there are no routes at all.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ASharedRouteIsKeptByThoseWithThePermission()
    {
        var author = World.As(World.AuthorA);
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(Create("Спільний", World.SignerA) with { IsShared = true })).Failure());

        var id = (await World.As(World.RegistrarA).SendAsync(Create("Спільний", World.SignerA) with { IsShared = true })).Ok();
        Assert.False(Assert.Single(await ListAsync(World.AuthorA)).CanEdit);
        Assert.True(Assert.Single(await ListAsync(World.RegistrarA)).CanEdit);
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(Update(id, "Мій", World.SignerA))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DeleteSavedRouteCommand(id))).Failure());

        // The owner of a personal route may not share it either.
        var own = (await author.SendAsync(Create("Моє", World.SignerA))).Ok();
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(Update(own, "Моє", World.SignerA) with { IsShared = true })).Failure());

        // Managing documents alone does not reach the base routes.
        var manager = World.As(World.AuthorA, permissions: new HashSet<string>([Permissions.Documents.Create, Permissions.Documents.Manage]));
        Assert.Equal(ErrorType.Forbidden, (await manager.SendAsync(Create("Керівник", World.SignerA) with { IsShared = true })).Failure());

        var reader = World.As(World.ReaderA);
        Assert.Equal(ErrorType.Forbidden, (await reader.SendAsync(Create("Читач", World.SignerA))).Failure());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reader.SendAsync(new ListSavedRoutesQuery()));
        Assert.Null((await World.As(World.RegistrarA).SendAsync(new DeleteSavedRouteCommand(id))).Error);
    }

    /// <summary>
    /// The owner who keeps the base routes shares a route; another one with the permission who takes it back becomes its owner.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ARouteTakenBackBelongsToWhoTookIt()
    {
        var second = World.Person("registrar.second@example.com", "Мельник", "Марія", World.World.A, World.Registrar);
        var id = (await World.As(World.RegistrarA).SendAsync(Create("Звіти", World.SignerA))).Ok();
        Assert.Null((await World.As(World.RegistrarA).SendAsync(Update(id, "Звіти", World.SignerA) with { IsShared = true })).Error);
        Assert.True(Assert.Single(await ListAsync(World.AuthorA)).IsShared);

        Assert.Null((await World.As(second).SendAsync(Update(id, "Звіти", World.SignerA))).Error);

        Assert.Empty(await ListAsync(World.AuthorA));
        Assert.Empty(await ListAsync(World.RegistrarA));
        Assert.False(Assert.Single(await ListAsync(second)).IsShared);
    }

    /// <summary>
    /// The shared routes come first, then the personal ones, each by name in the order of the Ukrainian alphabet.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task RoutesAreListedByName()
    {
        foreach (var name in new[] { "Їдальня", "Акти", "Ґрунти" })
        {
            (await World.As(World.RegistrarA).SendAsync(Create(name, World.SignerA))).Ok();
            (await World.As(World.RegistrarA).SendAsync(Create(name, World.SignerA) with { IsShared = true })).Ok();
        }

        Assert.Equal(
            [("Акти", true), ("Ґрунти", true), ("Їдальня", true), ("Акти", false), ("Ґрунти", false), ("Їдальня", false)],
            (await ListAsync(World.RegistrarA)).Select(static r => (r.Name, r.IsShared)));
    }

    /// <summary>
    /// A name is taken within one person's routes and within the shared ones, whatever its case; the same name in
    /// another list is free, until the route moves there.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ANameIsTakenOnlyInItsOwnList()
    {
        var registrar = World.As(World.RegistrarA);
        var personal = (await registrar.SendAsync(Create("Накази", World.SignerA))).Ok();
        (await registrar.SendAsync(Create("Накази", World.SignerA) with { IsShared = true })).Ok();
        (await World.As(World.AuthorA).SendAsync(Create("Накази", World.SignerA))).Ok();

        AssertNameTaken((await registrar.SendAsync(Create("НАКАЗИ", World.SignerA))).Error);
        AssertNameTaken((await registrar.SendAsync(Create("накази", World.SignerA) with { IsShared = true })).Error);
        AssertNameTaken((await registrar.SendAsync(Update(personal, "Накази", World.SignerA) with { IsShared = true })).Error);
        World.Db.ChangeTracker.Clear();

        // Its own name is no obstacle to a route.
        Assert.Null((await registrar.SendAsync(Update(personal, "накази", World.SignerA2))).Error);
    }

    /// <summary>
    /// A name another request took between the check and the save is refused the same way.
    /// </summary>
    /// <param name="isShared">Which list.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALostRaceForANameIsANameTaken(bool isShared)
    {
        await using var other = World.OpenContext();
        await using var db = World.OpenContext(new BeforeSave(() =>
        {
            other.SavedRoutes.Add(Route(World.RegistrarA.Id, "Гонка", isShared, World.SignerA.Id));
            other.SaveChanges();
        }));

        AssertNameTaken((await World.As(World.RegistrarA, db).SendAsync(Create("Гонка", World.SignerA) with { IsShared = isShared })).Error);
        Assert.Single(await World.Db.SavedRoutes.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The personal list and the shared one are full at their limits: neither a new route nor a moved one joins, while
    /// the routes there are still changed.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ListsHaveLimits()
    {
        var registrar = World.As(World.RegistrarA);
        var personal = Fill(SavedRoute.MaxPersonal, isShared: false);
        AssertLimit((await registrar.SendAsync(Create("Зайвий", World.SignerA))).Error);

        // Another person's list and the shared one have room of their own.
        (await World.As(World.AuthorA).SendAsync(Create("Зайвий", World.SignerA))).Ok();
        var shared = Fill(SavedRoute.MaxShared, isShared: true);
        AssertLimit((await registrar.SendAsync(Create("Зайвий", World.SignerA) with { IsShared = true })).Error);
        AssertLimit((await registrar.SendAsync(Update(personal, "Зайвий", World.SignerA) with { IsShared = true })).Error);
        AssertLimit((await registrar.SendAsync(Update(shared, "Зайвий", World.SignerA))).Error);
        World.Db.ChangeTracker.Clear();

        Assert.Null((await registrar.SendAsync(Update(personal, "Перейменований", World.SignerA))).Error);
        Assert.Null((await registrar.SendAsync(Update(shared, "Перейменований", World.SignerA) with { IsShared = true })).Error);
    }

    /// <summary>
    /// People who left or were blocked stay in the route, marked as unable to sign; a person nothing is known of has no
    /// name. Such a route is saved again only without them.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task PeopleAreShownAsTheyAreNow()
    {
        var author = World.As(World.AuthorA);
        var id = (await author.SendAsync(Create("Накази", World.SignerA, World.SignerA2, World.SignerS))).Ok();
        var unknown = Guid.NewGuid();
        World.Db.SavedRoutes.Add(Route(World.AuthorA.Id, "Старий", isShared: false, unknown));
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == World.SignerA2.Id).SetPositions([]);
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.World.Master.Users.Single(u => u.Id == World.SignerS.Id).SetActive(false);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var routes = await ListAsync(World.AuthorA);

        Assert.Equal(
            [(World.SignerA.FullName, true), (World.SignerA2.FullName, false), (World.SignerS.FullName, false)],
            People(routes[0]).Select(static s => (s.FullName!, s.CanTakePart)));
        Assert.Equal(new SavedRouteParticipantDto(unknown, null, null, null, null, ParticipantRole.Sign, false, RouteSourceKind.Person, null), Assert.Single(People(routes[1])));

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Update(id, "Накази", World.SignerA, World.SignerA2))).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create("Нові", World.SignerS))).Failure());
        World.Db.ChangeTracker.Clear();
        Assert.Null((await author.SendAsync(Update(id, "Накази", World.SignerA))).Error);
    }

    /// <summary>
    /// A person of another organization may be on a saved route: named with their organization and without the e-mail,
    /// while saving and listing the route copy no profile and admit nobody.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task APersonOfAnotherOrganizationIsDescribedAndNotAdmitted()
    {
        var guest = await PersonElsewhereAsync();

        (await World.As(World.AuthorA).SendAsync(Create("Договори", World.SignerA, guest))).Ok();
        var signer = People(Assert.Single(await ListAsync(World.AuthorA)))[1];

        Assert.Equal(new SavedRouteParticipantDto(guest.Id, guest.FullName, null, World.World.B.Name, null, ParticipantRole.Sign, true, RouteSourceKind.Person, null), signer);
        Assert.False(await World.Db.Members.AsNoTracking().AnyAsync(m => m.Id == guest.Id, TestContext.Current.CancellationToken));
        Assert.False(await World.World.Master.Participations.AsNoTracking().AnyAsync(p => p.UserId == guest.Id, TestContext.Current.CancellationToken));

        // Known here already (a signer of an earlier document): the same words, still no e-mail.
        World.Db.Members.Add(new Member(MemberProfile.Of(guest)));
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(signer, People(Assert.Single(await ListAsync(World.AuthorA)))[1]);
    }

    /// <summary>
    /// A person of another organization who may no longer sign there is not described to anyone.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task APersonWhoMayNotSignElsewhereIsRefusedAndNotNamed()
    {
        var guest = await PersonElsewhereAsync();
        World.PermissionsElsewhere[guest.Id] = new HashSet<string>([Permissions.Documents.View]);
        World.Db.SavedRoutes.Add(Route(World.AuthorA.Id, "Старий", isShared: false, guest.Id));
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new SavedRouteParticipantDto(guest.Id, null, null, null, null, ParticipantRole.Sign, false, RouteSourceKind.Person, null), Assert.Single(People(Assert.Single(await ListAsync(World.AuthorA)))));
        Assert.Equal(ErrorType.Validation, (await World.As(World.AuthorA).SendAsync(Create("Новий", guest))).Failure());
    }

    /// <summary>
    /// The rules of the domain answer as validation errors and leave nothing behind.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ABrokenRouteIsRefused()
    {
        var author = World.As(World.AuthorA);

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create("Без людей"))).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create(" ", World.SignerA))).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create("XAdES", World.SignerA) with { Signature = new(SignatureFormat.XAdES, null, null) })).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create("Рівень", World.SignerA) with { Signature = new(SignatureFormat.PAdES, null, "XL") })).Failure());

        Assert.Empty(await ListAsync(World.AuthorA));
        Assert.DoesNotContain(AuditActions.SavedRouteCreated, World.Audit.Actions());
    }

    /// <summary>
    /// However many routes and people, the list asks the databases the same number of times.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task PeopleAreReadAtOnce()
    {
        World.Db.SavedRoutes.Add(Route(World.AuthorA.Id, "Перший", isShared: false, World.SignerA.Id));
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var one = await CountAsync();
        World.Db.SavedRoutes.AddRange(Enumerable.Range(0, 5).Select(i => Route(World.AuthorA.Id, $"Маршрут {i}", isShared: false, World.SignerA2.Id, World.SignerS.Id, World.SignerA.Id)));
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(one, await CountAsync());

        async Task<int> CountAsync()
        {
            var recorder = new SqlRecorder();
            await using var db = World.OpenContext(recorder);
            Assert.NotEmpty(await World.As(World.AuthorA, db).SendAsync(new ListSavedRoutesQuery()));
            return recorder.Commands.Count;
        }
    }

    /// <summary>
    /// Routes saved at the same moment never pass the limit of their list together.
    /// </summary>
    /// <param name="isShared">Whether the list is the organization's.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoutesSavedAtTheSameMomentNeverPassTheLimitTogether(bool isShared)
    {
        var limit = isShared ? SavedRoute.MaxShared : SavedRoute.MaxPersonal;
        Fill(limit - 1, isShared);

        var results = await SendAtOnceAsync(World.RegistrarA, i => Create($"Новий {i}", World.SignerA) with { IsShared = isShared });

        AssertOneFits(results, "saved_route_limit");
        Assert.Equal(limit, await World.Db.Set<SavedRoute>().CountAsync(r => r.IsShared == isShared, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Asserts the refusal of a name taken.
    /// </summary>
    /// <param name="error">The error.</param>
    private static void AssertNameTaken(Error? error)
        => Assert.Equal((ErrorType.Conflict, "saved_route_name_taken", "Маршрут із такою назвою вже є. Вкажіть іншу назву."), (error!.Type, error.Code, error.Message));

    /// <summary>
    /// Asserts the refusal of a full list.
    /// </summary>
    /// <param name="error">The error.</param>
    private static void AssertLimit(Error? error) => Assert.Equal((ErrorType.Validation, "saved_route_limit"), (error!.Type, error.Code));

    /// <summary>
    /// The people of a route, stage by stage.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns>The people.</returns>
    private static List<SavedRouteParticipantDto> People(SavedRouteDto route) => [.. route.Stages.SelectMany(static s => s.Participants)];

    /// <summary>
    /// The command that keeps a personal sequential route without a signature of its own.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="signers">The people in signing order.</param>
    /// <returns>The command.</returns>
    private static CreateSavedRouteCommand Create(string name, params User[] signers)
        => new(name, false, ByFile, RouteOf.Sequence([.. signers.Select(static s => s.Id)]));

    /// <summary>
    /// The command that changes a route into a personal sequential one without a signature of its own.
    /// </summary>
    /// <param name="id">The route.</param>
    /// <param name="name">The name.</param>
    /// <param name="signers">The people in signing order.</param>
    /// <returns>The command.</returns>
    private static UpdateSavedRouteCommand Update(Guid id, string name, params User[] signers)
        => new(id, name, false, ByFile, RouteOf.Sequence([.. signers.Select(static s => s.Id)]));

    /// <summary>
    /// A route written past the slices.
    /// </summary>
    /// <param name="owner">The owner.</param>
    /// <param name="name">The name.</param>
    /// <param name="isShared">Whether it is shared.</param>
    /// <param name="signers">The people in signing order.</param>
    /// <returns>The route.</returns>
    private static SavedRoute Route(Guid owner, string name, bool isShared, params Guid[] signers)
    {
        var route = new SavedRoute(owner, name, isShared);
        route.SetStages(RouteOf.Sequence(signers));
        return route;
    }

    /// <summary>
    /// Fills a list of the registrar to its limit.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <param name="isShared">Which list.</param>
    /// <returns>One of the routes.</returns>
    private Guid Fill(int limit, bool isShared)
    {
        var routes = Enumerable.Range(1, limit).Select(i => Route(World.RegistrarA.Id, $"Маршрут {i}", isShared, World.SignerA.Id)).ToList();
        World.Db.SavedRoutes.AddRange(routes);
        World.Db.SaveChanges();
        return routes[0].Id;
    }

    /// <summary>
    /// Lists the routes as a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The routes.</returns>
    private Task<IReadOnlyList<SavedRouteDto>> ListAsync(User user) => World.As(user).SendAsync(new ListSavedRoutesQuery());

    /// <summary>
    /// Adds a person who signs documents in organization B only and of whom organization A has no profile copy.
    /// </summary>
    /// <returns>The person.</returns>
    private async Task<User> PersonElsewhereAsync()
    {
        var user = new User("elsewhere@example.com", "Нестеренко", "Ніна", null) { NormalizedEmail = "ELSEWHERE@EXAMPLE.COM" };
        World.World.Master.Users.Add(user);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.World.Master.Memberships.Add(new Membership(user.Id, World.World.B.Id, World.Clock.Now));
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.PermissionsElsewhere[user.Id] = new HashSet<string>([Permissions.Documents.Sign]);

        // The tests keep both organizations in one database, where the account was copied: organization A has no copy.
        World.Db.ChangeTracker.Clear();
        await World.Db.Members.Where(m => m.Id == user.Id).ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        return user;
    }

    /// <summary>
    /// Does something once right before the first save.
    /// </summary>
    /// <param name="action">What to do.</param>
    private sealed class BeforeSave(Action action) : SaveChangesInterceptor
    {
        /// <summary>
        /// Whether it was done.
        /// </summary>
        private bool _done;

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_done)
            {
                _done = true;
                action();
            }

            return ValueTask.FromResult(result);
        }
    }
}
