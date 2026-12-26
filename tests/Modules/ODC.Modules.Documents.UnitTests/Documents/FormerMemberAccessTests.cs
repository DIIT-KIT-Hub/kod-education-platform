using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// A person who left the organization and came back as a guest (a colleague reopened their chat, or put them on a new
/// route) sees only what they were admitted to since they left: none of what they authored or signed while they worked
/// there, and they change or delete nothing of it (review R2-T01).
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class FormerMemberAccessTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// What a guest holds in the organization (<see cref="OrganizationPermissions.Participant"/>).
    /// </summary>
    private static readonly IReadOnlySet<string> Guest = OrganizationPermissions.Participant;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_former_author_neither_sees_nor_changes_nor_deletes_the_documents_of_their_membership()
    {
        var draft = await CreateAsync(submit: false);
        var submitted = await CreateAsync(submit: true);
        Leave(World.AuthorA);

        var guest = World.As(World.AuthorA, permissions: Guest, access: OrganizationAccess.Guest);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentFileQuery(submitted))).Failure());
        foreach (var scope in Enum.GetValues<DocumentScope>())
        {
            Assert.Empty((await guest.SendAsync(new ListDocumentsQuery { Scope = scope })).Ok().Items);
        }

        var home = await guest.SendAsync(new GetDashboardQuery());
        Assert.Equal((0, 0), (home.MyDrafts, home.MyInSigning));

        // Deleting and changing the state need a member's power: the pipeline refuses a guest before any data is read.
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new DeleteDocumentCommand(draft))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ChangeDocumentStatusCommand(submitted, DocumentStatus.Draft))).Failure());

        // Even with the powers, a guest finds nothing of them.
        var empowered = World.As(World.AuthorA, permissions: new HashSet<string>([.. Guest, Permissions.Documents.Create, Permissions.Documents.Manage]), access: OrganizationAccess.Guest);
        Assert.Equal(ErrorType.NotFound, (await empowered.SendAsync(new DeleteDocumentCommand(draft))).Failure());
        Assert.Equal(ErrorType.NotFound, (await empowered.SendAsync(new ChangeDocumentStatusCommand(submitted, DocumentStatus.Draft))).Failure());
        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.RegistrarA, submitted)).Status);
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.RegistrarA, draft)).Status);
    }

    [Fact]
    public async Task A_former_signer_sees_only_the_routes_a_member_put_them_on_after_they_left()
    {
        var before = await CreateAsync(submit: true, signers: [World.SignerA, World.SignerA2]);
        Leave(World.SignerA);
        var evidence = new RouteParticipation(World.Db);
        Assert.False((await evidence.FindAsync([World.SignerA.Id], Token))[World.SignerA.Id]);

        World.Clock.Now += TimeSpan.FromMinutes(1);
        var after = await CreateAsync(submit: true, signers: [World.SignerA]);

        var guest = World.As(World.SignerA, permissions: Guest, access: OrganizationAccess.Guest);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(before))).Failure());
        Assert.True((await guest.SendAsync(new GetDocumentQuery(after))).Ok().Actions.CanSign);
        Assert.Equal([after], (await guest.SendAsync(new ListDocumentsQuery())).Ok().Items.Select(static d => d.Id));
        Assert.Equal([after], (await guest.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe })).Ok().Items.Select(static d => d.Id));
        Assert.True((await evidence.FindAsync([World.SignerA.Id], Token))[World.SignerA.Id]);

        // A guest who never worked here sees every route a member put them on.
        var outsider = World.As(World.SignerA2, permissions: Guest, access: OrganizationAccess.Guest);
        Assert.Equal([before], (await outsider.SendAsync(new ListDocumentsQuery())).Ok().Items.Select(static d => d.Id));
    }

    [Fact]
    public async Task A_former_signer_neither_takes_the_turn_nor_signs_a_route_of_their_membership()
    {
        // Review R7-N02: the route still names them and awaits their signature, but they left; the signing session and
        // the signature answer as for a document that does not exist, not with the route's own errors.
        var before = await CreateAsync(submit: true, signers: [World.SignerA]);
        Leave(World.SignerA);
        var guest = World.As(World.SignerA, permissions: Guest, access: OrganizationAccess.Guest);

        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new BeginSigningTurnCommand(before))).Failure());
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new EndSigningTurnCommand(before))).Failure());
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File([World.SignerA.Email!]);
        var signed = await guest.SendAsync(new AddSignatureCommand(
            before,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            SignatureChain.CadesLongTermCa,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "signature.p7s", "application/pkcs7-signature", bytes.Length),
            null));
        Assert.Equal(ErrorType.NotFound, signed.Failure());
        var document = await GetAsync(World.AuthorA, before);
        Assert.Empty(document.Signatures);
        Assert.Null(World.Db.Set<Document>().AsNoTracking().Single(d => d.Id == before).SigningTurnUserId);

        // A member put on a route after the departure signs it as before.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        var after = await CreateAsync(submit: true, signers: [World.SignerA]);
        Assert.True((await guest.SendAsync(new BeginSigningTurnCommand(after))).IsSuccess);
        Assert.True((await guest.SendAsync(new EndSigningTurnCommand(after))).IsSuccess);
    }

    [Fact]
    public async Task Saving_a_draft_that_still_names_a_former_member_lets_nobody_back_in()
    {
        // Review R2-Q02: only putting a person on the route (again) admits them, never saving what already names them.
        var draft = await CreateAsync(submit: false, signers: [World.SignerA, World.SignerA2]);
        Leave(World.SignerA);
        var guest = World.As(World.SignerA, permissions: Guest, access: OrganizationAccess.Guest);
        var evidence = new RouteParticipation(World.Db);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());

        // The author saves the draft after the departure, the route unchanged, then sends it for signing.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await Save(draft, [World.SignerA, World.SignerA2], submit: false)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(draft, DocumentStatus.InSigning))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(draft, DocumentStatus.Draft))).IsSuccess);

        // A changed route that keeps them keeps their admission as it was.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await Save(draft, [World.SignerA2, World.SignerA], submit: true)).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());
        Assert.False((await evidence.FindAsync([World.SignerA.Id], Token))[World.SignerA.Id]);

        // Taking them off and putting them on again is an admission from then on.
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(draft, DocumentStatus.Draft))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await Save(draft, [World.SignerA2], submit: false)).IsSuccess);
        Assert.True((await Save(draft, [World.SignerA2, World.SignerA], submit: true)).IsSuccess);
        Assert.True((await guest.SendAsync(new GetDocumentQuery(draft))).IsSuccess);
        Assert.True((await evidence.FindAsync([World.SignerA.Id], Token))[World.SignerA.Id]);
    }

    [Fact]
    public async Task A_former_member_is_told_only_of_the_documents_they_still_see()
    {
        // Review R2-T02: a person who left and was let in again as a guest hears nothing more of the routes of their
        // membership (neither their turn there nor the end of what they authored), only of a route put on them since.
        var before = await CreateAsync(submit: true, signers: [World.SignerA2, World.SignerA]);
        var authored = await CreateAsync(submit: true, signers: [World.SignerA2]);
        Leave(World.SignerA);
        Leave(World.AuthorA);
        World.Clock.Now += TimeSpan.FromMinutes(1);
        var after = (await World.As(World.RegistrarA).SendAsync(Create([World.SignerA2, World.SignerA], submit: true, unit: World.World.A.Id))).Ok();
        LoseThePositions(World.SignerA);
        LoseThePositions(World.AuthorA);

        Assert.True((await SignAsync(World.SignerA2, before)).IsSuccess);
        Assert.True((await SignAsync(World.SignerA2, authored)).IsSuccess);
        Assert.True((await SignAsync(World.SignerA2, after)).IsSuccess);

        var told = World.NotificationEvents.Received.Where(r => r.UserId == World.SignerA.Id || r.UserId == World.AuthorA.Id).ToList();
        var turn = Assert.Single(told);
        Assert.Equal((World.SignerA.Id, NotificationKind.DocumentToSign, after), (turn.UserId, turn.Notification.Kind, turn.Notification.EntityId));

        // A member still hears of everything they see.
        Assert.Contains(World.NotificationEvents.Received, r => r.UserId == World.RegistrarA.Id || r.UserId == World.SignerA2.Id);
        var facts = World.As(World.RegistrarA).Get<IDocumentFacts>();
        var signed = await facts.GetSigningAsync(authored, Token);
        Assert.NotNull(signed);
        Assert.False(signed.AuthorSeesIt);
        Assert.Empty((await facts.GetSigningAsync(before, Token))!.AwaitingSigners);
        Assert.Equal([World.SignerA.Id], (await facts.GetSigningAsync(after, Token))!.AwaitingSigners);
    }

    [Fact]
    public async Task An_author_without_the_power_to_author_documents_changes_none_of_their_own()
    {
        var draft = await CreateAsync(submit: false);
        var reader = World.As(World.AuthorA, permissions: new HashSet<string>([Permissions.Documents.View]));

        Assert.False((await reader.SendAsync(new GetDocumentQuery(draft))).Ok().Actions.CanDelete);
        Assert.Equal(ErrorType.Forbidden, (await reader.SendAsync(new DeleteDocumentCommand(draft))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new GetDocumentQuery(draft))).Ok().Actions.CanDelete);
    }

    /// <summary>
    /// Records that a person left organization A now (as the departure does: <c>Member.Leave</c>).
    /// </summary>
    /// <param name="user">The person.</param>
    private void Leave(ODC.Platform.Shared.Domain.Users.User user)
    {
        World.Db.Members.Single(m => m.Id == user.Id).Leave(World.Clock.Now);
        World.Db.SaveChanges();
    }

    /// <summary>
    /// Takes every position of a person who left away and lets them in again as a guest of organization A (an
    /// admitted participation), as a colleague's new route or chat would.
    /// </summary>
    /// <param name="user">The person.</param>
    private void LoseThePositions(ODC.Platform.Shared.Domain.Users.User user)
    {
        World.Db.Members.Include(static m => m.Positions).Single(m => m.Id == user.Id).SetPositions([]);
        World.Db.SaveChanges();

        // A route put on them since they left may already have admitted them (GuestsAdmitted after that request).
        var participation = World.World.Master.Participations.Local.SingleOrDefault(p => p.UserId == user.Id && p.OrganizationId == World.World.A.Id)
            ?? World.World.Master.Participations.SingleOrDefault(p => p.UserId == user.Id && p.OrganizationId == World.World.A.Id);
        if (participation is null)
        {
            World.World.Master.Participations.Add(new Participation(user.Id, World.World.A.Id, World.Clock.Now, admitted: true));
        }
        else
        {
            participation.Admit();
        }

        World.World.Master.SaveChanges();
    }

    /// <summary>
    /// Saves the draft as its author with another route.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="signers">The signers in route order.</param>
    /// <param name="submit">Whether to send it for signing after saving.</param>
    /// <returns>The result.</returns>
    private async Task<Result> Save(Guid draft, IReadOnlyList<ODC.Platform.Shared.Domain.Users.User> signers, bool submit)
        => await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            draft, await RevisionAsync(draft), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence([.. signers.Select(static s => s.Id)]), Cades, submit, null));
}
