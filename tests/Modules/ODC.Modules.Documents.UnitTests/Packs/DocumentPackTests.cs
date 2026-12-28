using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;
using ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Queries.GetDocumentPack;
using ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Packs;

/// <summary>
/// Installing a ready-made pack: the preview, what is created, what is left out, and that the result is the organization's.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentPackTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The settings of an ordinary type.
    /// </summary>
    private static readonly DocumentTypeSettings Plain = new(null, 200, true, null, false, null, []);

    [Fact]
    public async Task A_pack_is_shown_first_and_creates_ordinary_types_in_one_audited_step()
    {
        var preview = await PreviewAsync("hr");
        Assert.All(preview.Types, static t => Assert.Equal((DocumentPackItemState.New, (Guid?)null), (t.State, t.ExistingId)));
        Assert.Equal(DocumentPackItemState.PositionsMissing, preview.Route.State);

        var done = (await InstallAsync("hr", Codes(preview))).Ok();
        Assert.Equal((preview.Types.Count, (string?)null, 0), (done.Types.Count, done.RouteName, done.Skipped.Count));

        var types = await TypesAsync();
        var hire = types.Single(static t => t.Code == "HR-HIRE");
        Assert.Equal(("Наказ про прийняття на роботу", "{yyyy}/{n}-к-пр", true, true, false), (hire.Name, hire.NumberTemplate, hire.HasOwnNumbers, hire.CanDelete, hire.IsBuiltIn));
        Assert.Contains(hire.Fields, static f => f is { Key: "employee", IsRequired: true });
        Assert.Equal(AuditActions.DocumentPackInstalled, Assert.Single(World.Audit.Actions(), static a => a.StartsWith("documents.pack", StringComparison.Ordinal)));

        var listed = await Keeper().SendAsync(new ListDocumentPacksQuery());
        Assert.Equal(["hr", "education", "accounting"], listed.Select(static p => p.Id));
        Assert.Equal((World.Clock.Now, "Єременко Євген", 1), (listed[0].Installation!.InstalledAt, listed[0].Installation!.InstalledBy, listed[0].Installation!.Version));
        Assert.Null(listed[1].Installation);
        Assert.All((await PreviewAsync("hr")).Types, static t => Assert.Equal(DocumentPackItemState.Exists, t.State));
    }

    [Fact]
    public async Task Both_packs_stand_beside_each_other()
    {
        (await InstallAsync("hr", Codes(await PreviewAsync("hr")))).Ok();
        var education = await PreviewAsync("education");

        Assert.All(education.Types, static t => Assert.Equal(DocumentPackItemState.New, t.State));
        Assert.Empty((await InstallAsync("education", Codes(education))).Ok().Skipped);
    }

    [Fact]
    public async Task Installing_again_adds_only_what_is_missing_and_a_deleted_type_only_when_asked()
    {
        var first = (await InstallAsync("hr", ["hr-hire", "hr-leave"])).Ok();
        var hire = first.Types.Single(static t => t.Name == "Наказ про прийняття на роботу").Id;
        var leave = first.Types.Single(t => t.Id != hire).Id;
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(hire, "Прийом на роботу", Plain))).IsSuccess);
        Assert.True((await Keeper().SendAsync(new DeleteDocumentTypeCommand(leave))).IsSuccess);

        var preview = await PreviewAsync("hr");
        Assert.Equal((DocumentPackItemState.Exists, (Guid?)hire), (StateOf(preview, "hr-hire"), preview.Types.Single(static t => t.Code == "hr-hire").ExistingId));
        Assert.Equal(DocumentPackItemState.Removed, StateOf(preview, "hr-leave"));
        Assert.Equal(DocumentPackItemState.New, StateOf(preview, "hr-trip"));

        var second = (await InstallAsync("hr", ["hr-hire", "hr-trip"])).Ok();
        Assert.Equal("Наказ про відрядження", Assert.Single(second.Types).Name);
        Assert.Equal("Наказ про прийняття на роботу", Assert.Single(second.Skipped));

        // What the organization changed stays as it is, and what it deleted does not come back by itself.
        var types = await TypesAsync();
        Assert.Equal(("Прийом на роботу", 0), (types.Single(t => t.Id == hire).Name, types.Single(t => t.Id == hire).Fields.Count));
        Assert.DoesNotContain(types, static t => t.Code == "HR-LEAVE");

        Assert.Single((await InstallAsync("hr", ["hr-leave"])).Ok().Types);
        Assert.Equal(3, await Dated.Set<InstalledDocumentPack>().CountAsync(Token));

        // Nothing to create leaves no record.
        Assert.Empty((await InstallAsync("hr", ["hr-leave"])).Ok().Types);
        Assert.Equal(3, await Dated.Set<InstalledDocumentPack>().CountAsync(Token));
    }

    [Fact]
    public async Task A_name_or_numbers_of_another_type_leave_the_type_out_and_change_nothing()
    {
        var namesake = (await CreateTypeAsync("own-leave", "НАКАЗ про відпустку", Plain)).Ok();
        (await CreateTypeAsync("own-trip", "Поїздка", Plain with { NumberTemplate = "{yyyy}/{n}-к-вд" })).Ok();

        var preview = await PreviewAsync("hr");
        Assert.Equal((DocumentPackItemState.NameTaken, (Guid?)namesake), (StateOf(preview, "hr-leave"), preview.Types.Single(static t => t.Code == "hr-leave").ExistingId));
        Assert.Equal(DocumentPackItemState.NumberTaken, StateOf(preview, "hr-trip"));

        var done = (await InstallAsync("hr", ["hr-leave", "hr-trip", "hr-hire"])).Ok();
        Assert.Single(done.Types);
        Assert.Equal(["Наказ про відпустку", "Наказ про відрядження"], done.Skipped);
        Assert.Equal("НАКАЗ про відпустку", (await TypesAsync()).Single(t => t.Id == namesake).Name);
    }

    [Fact]
    public async Task A_pack_that_does_not_fit_the_limit_creates_nothing()
    {
        var free = DocumentType.MaxTypes - BuiltInDocumentTypes.All.Count;
        Dated.Set<DocumentType>().AddRange(Enumerable.Range(1, free - 1).Select(static n => new DocumentType($"fill-{n}", $"Вид {n}")));
        await Dated.SaveChangesAsync(Token);

        Assert.Equal(1, (await PreviewAsync("hr")).FreeTypes);
        var refused = await InstallAsync("hr", ["hr-hire", "hr-leave"]);

        Assert.Equal("document_type_limit", refused.Error?.Code);
        Assert.Contains("101", refused.Error!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(await TypesAsync(), static t => t.Code.StartsWith("HR-", StringComparison.Ordinal));
        Assert.Empty(await Dated.Set<InstalledDocumentPack>().ToListAsync(Token));
        Assert.Single((await InstallAsync("hr", ["hr-hire"])).Ok().Types);
    }

    [Fact]
    public async Task The_route_goes_to_the_positions_held_here_and_the_orders_begin_with_it()
    {
        var head = World.World.AddRole(SystemRoles.Head, Permissions.Documents.View, Permissions.Documents.Sign);
        World.Person("head.a@example.com", "Керівник", "Олена", World.World.A, head);

        Assert.Equal(DocumentPackItemState.New, (await PreviewAsync("hr")).Route.State);
        var done = (await InstallAsync("hr", ["hr-hire", "hr-leave-request"], includeRoute: true)).Ok();
        Assert.Equal("Кадровий наказ", done.RouteName);

        Dated.ChangeTracker.Clear();
        var route = await Dated.Set<SavedRoute>().Include(static r => r.Signers).SingleAsync(Token);
        Assert.True(route.IsShared);
        Assert.Equal(
            [(ParticipantRole.Approve, (Guid?)World.World.AHr.Id), (ParticipantRole.Sign, (Guid?)World.World.A.Id)],
            route.Signers.Select(static s => s.Place).OrderBy(static p => p.Role == ParticipantRole.Sign).Select(static p => (p.Role, p.Address?.SourceId)));
        var types = await TypesAsync();
        Assert.Equal(route.Id, types.Single(static t => t.Code == "HR-HIRE").DefaultRouteId);
        Assert.Null(types.Single(static t => t.Code == "HR-LEAVE-REQUEST").DefaultRouteId);

        // A type added later begins with the same route, which is not created twice.
        Assert.Equal(DocumentPackItemState.Exists, (await PreviewAsync("hr")).Route.State);
        Assert.Null((await InstallAsync("hr", ["hr-leave"], includeRoute: true)).Ok().RouteName);
        Assert.Equal(route.Id, (await TypesAsync()).Single(static t => t.Code == "HR-LEAVE").DefaultRouteId);
    }

    [Fact]
    public async Task A_head_of_a_nested_organization_is_no_head_of_this_one()
    {
        var head = World.World.AddRole(SystemRoles.Head, Permissions.Documents.View, Permissions.Documents.Sign);
        World.Person("head.s@example.com", "Керівник", "Степан", World.World.S, head);

        Assert.Equal(DocumentPackItemState.PositionsMissing, (await PreviewAsync("hr")).Route.State);
    }

    [Fact]
    public async Task Only_who_keeps_the_types_sees_and_installs_a_pack()
    {
        var author = Member(World.AuthorA);
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new GetDocumentPackQuery("hr"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new InstallDocumentPackCommand("hr", ["hr-hire"], false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new InstallDocumentPackCommand("hr", ["hr-hire"], false))).Failure());
    }

    [Fact]
    public async Task Whoever_does_not_keep_the_base_routes_gets_the_types_alone()
    {
        var keeper = World.As(World.RegistrarA, Dated, new HashSet<string>(StringComparer.Ordinal) { Permissions.Documents.View, Permissions.Documents.ManageTypes });
        Assert.Equal(DocumentPackItemState.NotAllowed, (await keeper.SendAsync(new GetDocumentPackQuery("hr"))).Ok().Route.State);

        var done = (await keeper.SendAsync(new InstallDocumentPackCommand("hr", ["hr-hire"], true))).Ok();
        Assert.Equal((1, (string?)null), (done.Types.Count, done.RouteName));
        Assert.Empty(await Dated.Set<SavedRoute>().ToListAsync(Token));
    }

    [Fact]
    public async Task An_unknown_pack_or_type_and_an_empty_choice_are_refused()
    {
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new GetDocumentPackQuery("legal"))).Failure());
        Assert.Equal(ErrorType.NotFound, (await InstallAsync("legal", ["hr-hire"])).Failure());
        Assert.Equal(ErrorType.Validation, (await InstallAsync("hr", ["education-order"])).Failure());
        Assert.Equal(ErrorType.Validation, (await InstallAsync("hr", [])).Failure());
    }

    [Fact]
    public async Task Installations_at_the_same_moment_never_pass_the_limit_of_the_types_together()
    {
        string[] codes = ["hr-hire", "hr-dismissal", "hr-transfer", "hr-leave", "hr-trip", "hr-incentive", "hr-job-description", "hr-overtime"];
        await FillAsync(Enumerable.Range(1, DocumentType.MaxTypes - 1 - BuiltInDocumentTypes.All.Count).Select(static i => new DocumentType($"T{i}", $"Вид {i}")));

        var results = await SendAtOnceAsync(World.RegistrarA, i => new InstallDocumentPackCommand("hr", [codes[i]], false));

        AssertOneFits(results, "document_type_limit");
        Assert.Equal(DocumentType.MaxTypes, await World.Db.Set<DocumentType>().CountAsync(Token));
    }

    /// <summary>
    /// The codes of every type of a preview.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <returns>The codes.</returns>
    private static List<string> Codes(DocumentPackPreviewDto preview) => [.. preview.Types.Select(static t => t.Code)];

    /// <summary>
    /// What installing does with a type.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <param name="code">The type.</param>
    /// <returns>The state.</returns>
    private static DocumentPackItemState StateOf(DocumentPackPreviewDto preview, string code) => preview.Types.Single(t => t.Code == code).State;

    /// <summary>
    /// Whoever keeps the types and the base routes of organization A.
    /// </summary>
    /// <returns>Their session.</returns>
    private DocumentWorld.Session Keeper() => Member(World.RegistrarA);

    /// <summary>
    /// Previews a pack.
    /// </summary>
    /// <param name="id">The pack.</param>
    /// <returns>The preview.</returns>
    private async Task<DocumentPackPreviewDto> PreviewAsync(string id) => (await Keeper().SendAsync(new GetDocumentPackQuery(id))).Ok();

    /// <summary>
    /// Installs a choice of a pack.
    /// </summary>
    /// <param name="id">The pack.</param>
    /// <param name="codes">The types.</param>
    /// <param name="includeRoute">Whether to take the route too.</param>
    /// <returns>The outcome.</returns>
    private Task<Result<DocumentPackInstallationDto>> InstallAsync(string id, List<string> codes, bool includeRoute = false)
        => Keeper().SendAsync(new InstallDocumentPackCommand(id, codes, includeRoute));

    /// <summary>
    /// Adds a type by hand.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="settings">Everything else.</param>
    /// <returns>The type.</returns>
    private Task<Result<Guid>> CreateTypeAsync(string code, string name, DocumentTypeSettings settings)
        => Keeper().SendAsync(new CreateDocumentTypeCommand(code, name, settings));

    /// <summary>
    /// Reads the types of the organization.
    /// </summary>
    /// <returns>The types.</returns>
    private Task<IReadOnlyList<DocumentTypeDto>> TypesAsync() => Keeper().SendAsync(new ListManagedDocumentTypesQuery());
}
