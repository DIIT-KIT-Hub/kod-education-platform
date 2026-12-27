using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;
using ODC.Modules.Documents.Documents.Seals.Queries.ListSealUsers;
using ODC.Modules.Documents.Documents.Seals.Queries.ListSealUses;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The electronic seal of the organization as a step of a route: who may be asked for it, what the server demands of it, how
/// it is shown and who reads the journal of its uses.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SealTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The code of organization A in the state register.
    /// </summary>
    private const string Code = "00032112";

    [Fact]
    public async Task The_seal_is_put_after_the_signature_and_completes_the_route()
    {
        SetCode(Code);
        var keeper = Keeper();

        // The number of the keeper is nobody's business here: the seal is the organization's.
        World.SetTaxNumber(keeper, null, confirmed: false);
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)), RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.Null(World.Verifier.Last!.SealOf);
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == keeper.Id && r.Notification.Kind == NotificationKind.DocumentToSeal);

        var card = await GetAsync(keeper, id);
        Assert.Equal((true, false), (card.Actions.CanSeal, card.Actions.CanSign));
        var session = (await Member(keeper).SendAsync(new BeginSigningTurnCommand(id))).Ok();
        Assert.Equal((Code, World.World.A.Name), (session.Seal?.Code, session.Seal?.Name));
        (await SignAsync(keeper, id)).Ok();

        Assert.Equal(Code, World.Verifier.Last.SealOf);
        var done = await GetAsync(World.AuthorA, id);
        Assert.Equal(DocumentStatus.Signed, done.Status);
        var seal = Assert.Single(done.Signatures, static s => s.Kind == SignatureKind.Seal);
        Assert.Equal((keeper.Id, Code, DocumentWorld.ScriptedSignatureVerifier.SealName), (seal.UserId, seal.OrganizationCode, seal.OrganizationName));
        var signature = Assert.Single(done.Signatures, static s => s.Kind == SignatureKind.Signature);
        Assert.Null(signature.OrganizationCode);
        Assert.Contains(AuditActions.DocumentSealed, World.Audit.Actions());

        var history = (await Member(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        Assert.Equal(keeper.Id, Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.Sealed).Actor?.Id);
        var protocol = (await Member(World.AuthorA).SendAsync(new GetDocumentVerificationQuery(id))).Ok();
        var evidence = Assert.Single(protocol.Signatures, static s => s.Kind == SignatureKind.Seal);
        Assert.Equal((keeper.FullName, Code), (evidence.UserName, evidence.OrganizationCode));
    }

    [Fact]
    public async Task A_route_with_a_seal_alone_ends_signed()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));

        (await SignAsync(keeper, id)).Ok();

        Assert.Equal(DocumentStatus.Signed, (await GetAsync(World.AuthorA, id)).Status);
    }

    [Fact]
    public async Task A_document_approved_and_sealed_has_no_party_to_annul_it()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)), RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        var submitted = (await GetAsync(World.SignerA, id)).SubmittedAt!.Value;
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, submitted, null))).IsSuccess);
        (await SignAsync(keeper, id)).Ok();

        // The status promises a signature, and nobody signed as themselves: the card names no approver the server would refuse.
        var card = await GetAsync(World.AuthorA, id);
        Assert.Equal((DocumentStatus.Signed, true), (card.Status, card.Actions.CanAnnul));
        Assert.Empty(card.AnnulmentParties);
        var refused = await Member(World.AuthorA).SendAsync(new StartAnnulmentCommand(id, "Помилка в реквізитах."));
        Assert.Equal(AnnulmentRules.PartiesUnavailableCode, refused.Error?.Code);
    }

    [Fact]
    public async Task The_public_page_names_the_organization_and_never_the_employee()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        (await SignAsync(keeper, id)).Ok();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        var address = VerificationAddress.Read(code.Address![(code.Address!.LastIndexOf('/') + 1)..]);
        var facts = await Member(World.AuthorA).Get<PublicVerification>().FindAsync(VerificationCodes.HashOf(address!.Code), Token);

        var shown = Assert.Single(facts!.Signatures);
        Assert.Equal(ParticipantRole.Seal, shown.Role);
        Assert.Contains(DocumentWorld.ScriptedSignatureVerifier.SealName, shown.SignerName, StringComparison.Ordinal);
        Assert.Contains(Code, shown.SignerName, StringComparison.Ordinal);
        Assert.DoesNotContain(keeper.LastName, shown.SignerName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_code_of_the_organization_no_turn_begins()
    {
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));

        var turn = await Member(keeper).SendAsync(new BeginSigningTurnCommand(id));
        var put = await SignAsync(keeper, id);

        Assert.Equal((ErrorType.Conflict, SealKeepers.CodeRequiredCode), (turn.Failure(), turn.Error?.Code));
        Assert.Equal(SealKeepers.CodeRequiredCode, put.Error?.Code);
        Assert.Null(World.Verifier.Last);
    }

    [Fact]
    public async Task Only_a_holder_of_the_permission_in_the_organization_is_asked_for_the_seal()
    {
        var keeper = Keeper();
        var elsewhere = Keeper("keeper.b@example.com", World.World.BProj);

        // A signer without the permission, a person of another organization, one who only reads.
        foreach (var person in new[] { World.SignerA, elsewhere, World.ReaderA })
        {
            Assert.False((await TryAsync(RouteOf.Stage((person.Id, ParticipantRole.Seal)))).IsSuccess);
        }

        Assert.True((await TryAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)))).IsSuccess);

        // Nor does the permission make a signer of them.
        Assert.False((await TryAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Sign)))).IsSuccess);
        var found = await Member(World.AuthorA).SendAsync(new ListSignerOptionsQuery("Печаткін", ParticipantRole.Seal));
        Assert.Contains(found, p => p.Id == keeper.Id);
        Assert.Empty(await Member(World.AuthorA).SendAsync(new ListSignerOptionsQuery("Бондар", ParticipantRole.Seal)));
    }

    [Fact]
    public async Task A_stage_asks_for_one_seal_and_a_route_for_three()
    {
        var keepers = Enumerable.Range(1, 4).Select(n => Keeper($"keeper{n}@example.com")).ToList();
        RouteStage Seal(int index) => RouteOf.Stage((keepers[index].Id, ParticipantRole.Seal));

        Assert.False((await TryAsync(RouteOf.Stage((keepers[0].Id, ParticipantRole.Seal), (keepers[1].Id, ParticipantRole.Seal)))).IsSuccess);
        Assert.False((await TryAsync(Seal(0), Seal(1), Seal(2), Seal(3))).IsSuccess);
        Assert.True((await TryAsync(Seal(0), Seal(1), Seal(2))).IsSuccess);
    }

    [Fact]
    public async Task Whoever_lost_the_permission_puts_no_seal()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        Dated.ChangeTracker.Clear();
        var member = await World.Db.Members.Include(static m => m.Positions).SingleAsync(m => m.Id == keeper.Id, Token);
        member.SetPositions([(World.World.AHr.Id, World.Reader.Id, (string?)null, true)]);
        await World.Db.SaveChangesAsync(Token);

        var refused = await World.As(keeper, permissions: new HashSet<string>([Permissions.Documents.View, Permissions.Documents.Seal])).SendAsync(new BeginSigningTurnCommand(id));

        Assert.Equal(ErrorType.Forbidden, refused.Failure());
    }

    [Fact]
    public async Task Declining_to_put_the_seal_returns_the_document_and_is_audited_as_such()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));

        Assert.True((await Member(keeper).SendAsync(new RejectDocumentCommand(id, "Немає підпису керівника"))).IsSuccess);

        Assert.Equal(DocumentStatus.Rejected, (await GetAsync(World.AuthorA, id)).Status);
        Assert.Contains(AuditActions.DocumentSealDeclined, World.Audit.Actions());
        Assert.DoesNotContain(AuditActions.DocumentRejected, World.Audit.Actions());
    }

    [Fact]
    public async Task The_verifiers_refusal_of_another_organizations_seal_keeps_nothing()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        World.Verifier.Refusal = Error.Conflict("Це печатка іншої організації.", DocumentSignatureVerifier.OtherOrganizationCode);

        Assert.Equal(DocumentSignatureVerifier.OtherOrganizationCode, (await SignAsync(keeper, id)).Error?.Code);

        Assert.Empty((await GetAsync(World.AuthorA, id)).Signatures);
        Assert.Empty((await Member(keeper).SendAsync(new ListSealUsesQuery())).Items);
    }

    [Fact]
    public async Task The_journal_tells_the_uses_where_a_position_grants_it()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        (await SignAsync(keeper, id)).Ok();
        var audit = World.World.AddRole("seal-auditor", Permissions.Audit.View);
        var auditor = World.Person("auditor.a@example.com", "Ревізор", "Роман", World.World.A, audit);
        var below = World.Person("auditor.s@example.com", "Ревізор", "Семен", World.World.SDev, audit);

        var own = Assert.Single((await Member(keeper).SendAsync(new ListSealUsesQuery())).Items);
        Assert.Equal((keeper.Id, Code, (Guid?)id, false), (own.UserId, own.OrganizationCode, own.DocumentId, own.IsAnnulled));

        // An auditor without the documents learns the number and nothing more of the document.
        var seen = Assert.Single((await Member(auditor).SendAsync(new ListSealUsesQuery())).Items);
        Assert.Equal((own.RegistrationNumber, (Guid?)null, (string?)null), (seen.RegistrationNumber, seen.DocumentId, seen.DocumentTitle));

        // The auditor of a subsidiary has no say in the seal of the organization above.
        Assert.Empty((await Member(below).SendAsync(new ListSealUsesQuery())).Items);

        var day = new DateOnly(2026, 10, 21);
        Assert.Single((await Member(keeper).SendAsync(new ListSealUsesQuery { From = day, To = day, UserId = keeper.Id })).Items);
        Assert.Empty((await Member(keeper).SendAsync(new ListSealUsesQuery { From = day.AddDays(1) })).Items);
        Assert.Empty((await Member(keeper).SendAsync(new ListSealUsesQuery { To = day.AddDays(-1) })).Items);
        Assert.Empty((await Member(keeper).SendAsync(new ListSealUsesQuery { UserId = World.SignerA.Id })).Items);
        Assert.Equal([keeper.Id], (await Member(keeper).SendAsync(new ListSealUsersQuery())).Select(static p => p.Id));
    }

    [Fact]
    public async Task The_journal_is_sorted_by_every_column_and_by_no_title_the_reader_may_not_see()
    {
        SetCode(Code);
        var keeper = Keeper();
        var role = World.World.AddRole("second-keeper", Permissions.Documents.View, Permissions.Documents.Seal);
        var other = World.Person("anna.a@example.com", "Гербенко", "Ганна", World.World.AHr, role);
        var first = await SealAsync(keeper, "Яблука");
        Pass(TimeSpan.FromHours(1));
        var second = await SealAsync(other, "Абрикоси");
        var auditor = World.Person("auditor.a@example.com", "Ревізор", "Роман", World.World.A, World.World.AddRole("seal-auditor", Permissions.Audit.View));

        foreach (var reader in new[] { keeper, auditor })
        {
            // By the number, which the journal tells of every use: the titles would give the other order.
            Assert.Equal([first, second], await OrderAsync("document", descending: false));
            Assert.Equal([second, first], await OrderAsync("document", descending: true));
            Assert.Equal([first, second], await OrderAsync("used", descending: false));
            Assert.Equal([second, first], await OrderAsync("used", descending: true));
            foreach (var column in new[] { "person", "certificate" })
            {
                Assert.Equal([second, first], await OrderAsync(column, descending: false));
                Assert.Equal([first, second], await OrderAsync(column, descending: true));
            }

            // One organization: the uses keep one order both ways.
            Assert.Equal(await OrderAsync("organization", descending: false), await OrderAsync("organization", descending: true));

            async Task<List<string>> OrderAsync(string sortBy, bool descending)
                => [.. (await Member(reader).SendAsync(new ListSealUsesQuery { SortBy = sortBy, Descending = descending })).Items.Select(static u => u.RegistrationNumber)];
        }

        async Task<string> SealAsync(User person, string title)
        {
            var id = (await Member(World.AuthorA).SendAsync(Create([], submit: true, title: title) with { Stages = [RouteOf.Stage((person.Id, ParticipantRole.Seal))] })).Ok();
            (await SignAsync(person, id)).Ok();
            return (await GetAsync(World.AuthorA, id)).RegistrationNumber!;
        }
    }

    [Fact]
    public async Task The_export_of_the_journal_writes_no_formula_and_is_audited()
    {
        SetCode(Code);
        var keeper = Keeper();
        var id = await SendAsync(RouteOf.Stage((keeper.Id, ParticipantRole.Seal)));
        (await SignAsync(keeper, id)).Ok();

        var file = (await Member(keeper).SendAsync(new ExportSealUsesQuery(RegisterFormat.Csv, null, null, keeper.Id))).Ok();
        await using var content = file.Content;
        using var reader = new StreamReader(content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);

        Assert.Contains("'=HYPERLINK", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"=HYPERLINK", text, StringComparison.Ordinal);
        Assert.Contains(Code, text, StringComparison.Ordinal);
        Assert.Contains(keeper.Id.ToString(), Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.SealUsesExported).Details, StringComparison.Ordinal);
    }

    /// <summary>
    /// Enters the code of organization A.
    /// </summary>
    /// <param name="code">The code.</param>
    private void SetCode(string code)
    {
        World.World.A.SetEdrpou(code);
        World.Db.SaveChanges();
    }

    /// <summary>
    /// Adds a person entrusted with the seal.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="unit">The unit of their position (the HR division of A by default).</param>
    /// <returns>The person.</returns>
    private User Keeper(string email = "keeper.a@example.com", OrganizationUnit? unit = null)
    {
        var role = World.World.AddRole($"keeper-{Guid.NewGuid():N}"[..16], Permissions.Documents.View, Permissions.Documents.Seal);
        return World.Person(email, "Печаткін", "Павло", unit ?? World.World.AHr, role);
    }

    /// <summary>
    /// Registers a document of organization A and sends it at once.
    /// </summary>
    /// <param name="stages">The route.</param>
    /// <returns>The outcome.</returns>
    private Task<Result<Guid>> TryAsync(params RouteStage[] stages)
        => Member(World.AuthorA).SendAsync(Create([], submit: true, title: "=HYPERLINK(1)") with { Stages = stages });

    /// <summary>
    /// Registers a document of organization A and sends it.
    /// </summary>
    /// <param name="stages">The route.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SendAsync(params RouteStage[] stages) => (await TryAsync(stages)).Ok();
}
