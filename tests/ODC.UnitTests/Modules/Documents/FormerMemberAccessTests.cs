using Microsoft.EntityFrameworkCore;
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
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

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
    public async Task Saving_a_route_again_admits_its_signers_from_then_on()
    {
        var draft = await CreateAsync(submit: false, signers: [World.SignerA]);
        Leave(World.SignerA);
        var guest = World.As(World.SignerA, permissions: Guest, access: OrganizationAccess.Guest);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());

        // The author saves the same route after the departure: an explicit admission.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(draft, DocumentStatus.InSigning))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new GetDocumentQuery(draft))).Failure());
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(draft, DocumentStatus.Draft))).IsSuccess);
        Assert.True((await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            draft, "Наказ", null, DocumentKind.Order, World.World.AHr.Id, SigningMode.Sequential, [World.SignerA.Id], Cades, true, null))).IsSuccess);
        Assert.True((await guest.SendAsync(new GetDocumentQuery(draft))).IsSuccess);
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
}
