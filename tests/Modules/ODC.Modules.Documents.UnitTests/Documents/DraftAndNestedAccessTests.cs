using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Two decisions of the owner after the audit of 2026-12-22: a document opens to its signers when it is sent to them,
/// never while it is a draft that only names them (OBJ-09), and what a position grants in one nested organization opens
/// nothing of another in the same database (TEN-07).
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DraftAndNestedAccessTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_draft_opens_to_its_signers_only_when_it_is_sent_and_closes_when_it_is_withdrawn()
    {
        var id = await CreateAsync(submit: false, signers: [World.SignerA]);
        await AssertHiddenAsync(World.SignerA, id);

        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.True((await GetAsync(World.SignerA, id)).Actions.CanSign);
        Assert.True((await World.As(World.SignerA).SendAsync(new GetDocumentFileQuery(id))).IsSuccess);

        await SetStatusAsync(id, DocumentStatus.Draft);
        await AssertHiddenAsync(World.SignerA, id);

        // Those who see the document by their permissions still see the draft.
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.RegistrarA, id)).Status);
    }

    [Fact]
    public async Task A_person_put_on_the_route_of_a_refused_document_sees_it_when_it_is_sent_again()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        Assert.True((await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);

        Assert.True((await SaveAsync(id, submit: false, World.SignerA, World.SignerA2)).IsSuccess);
        await AssertHiddenAsync(World.SignerA2, id);
        Assert.Equal(DocumentStatus.Rejected, (await GetAsync(World.SignerA, id)).Status);

        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.Equal(DocumentStatus.InSigning, (await GetAsync(World.SignerA2, id)).Status);
    }

    [Fact]
    public async Task A_signer_keeps_seeing_the_document_that_holds_their_annulled_signature()
    {
        var id = await CreateAsync(submit: true, signers: [World.SignerA, World.SignerA2]);
        (await SignAsync(World.SignerA, id)).Ok();
        Assert.True((await World.As(World.SignerA2).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);

        // The new file annuls the signature; sent and withdrawn, the document is a draft again.
        Assert.True((await SaveAsync(id, submit: true, [World.SignerA, World.SignerA2], Upload("other.pdf", "%PDF-1.4 other"))).IsSuccess);
        await SetStatusAsync(id, DocumentStatus.Draft);

        Assert.Equal(World.SignerA.Id, Assert.Single((await GetAsync(World.SignerA, id)).AnnulledSignatures).UserId);
        await AssertHiddenAsync(World.SignerA2, id);
    }

    [Fact]
    public async Task A_signer_of_another_organization_is_let_in_when_the_draft_is_sent()
    {
        var guest = new User("guest@example.com", "Мельник", "Марко", null) { NormalizedEmail = "GUEST@EXAMPLE.COM" };
        World.World.Master.Users.Add(guest);
        await World.World.Master.SaveChangesAsync(Token);

        // The tests keep both organizations in one database, where the account was copied: organization A has no copy.
        World.Db.ChangeTracker.Clear();
        await World.Db.Members.Where(m => m.Id == guest.Id).ExecuteDeleteAsync(Token);
        World.World.WorksElsewhere(guest, World.World.B.Id);
        World.PermissionsElsewhere[guest.Id] = new HashSet<string>([Permissions.Documents.View, Permissions.Documents.Sign]);
        var evidence = new RouteParticipation(World.Db);

        // The route points at a copy of the profile, which opens nothing.
        var id = await CreateAsync(submit: false, signers: [guest]);
        Assert.True(await World.Db.Members.AsNoTracking().AnyAsync(m => m.Id == guest.Id, Token));
        Assert.False(await IsAdmittedAsync(guest));
        Assert.Empty(await evidence.FindAsync([guest.Id], Token));
        var session = World.As(guest, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);
        Assert.Equal(ErrorType.NotFound, (await session.SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.Empty((await session.SendAsync(new ListDocumentsQuery())).Ok().Items);

        // Sent from the card, which saves no route.
        await SetStatusAsync(id, DocumentStatus.InSigning);
        Assert.True(await IsAdmittedAsync(guest));
        Assert.True((await evidence.FindAsync([guest.Id], Token))[guest.Id]);
        Assert.True((await session.SendAsync(new GetDocumentQuery(id))).Ok().Actions.CanSign);
    }

    [Fact]
    public async Task The_head_of_one_nested_organization_sees_and_manages_nothing_of_another_where_they_are_a_clerk()
    {
        // The registrar of S (its documents and their management) works in the HR division of A as a clerk.
        var person = World.World.AddPerson("registrar.s@example.com", (World.World.S, World.Registrar, true), (World.World.AHr, World.Clerk, false));
        var ofA = await CreateAsync(submit: true, signers: [World.SignerA]);
        var signedByThem = await CreateAsync(submit: true, signers: [person]);
        var ofS = (await World.As(World.SignerS).SendAsync(Create([World.SignerS], submit: true, unit: World.World.SDev.Id))).Ok();

        await AssertHiddenAsync(person, ofA);
        var listed = (await World.As(person).SendAsync(new ListDocumentsQuery())).Ok().Items.Select(static d => d.Id);
        Assert.Equal(new[] { signedByThem, ofS }.Order(), listed.Order());

        // What they sign in A is still not theirs to delete; the documents of S are.
        Assert.False((await GetAsync(person, signedByThem)).Actions.CanDelete);
        Assert.Equal(ErrorType.Forbidden, (await World.As(person).SendAsync(new DeleteDocumentCommand(signedByThem))).Failure());
        Assert.True((await GetAsync(person, ofS)).Actions.CanDelete);

        // They author in S everywhere and in A only under their own unit.
        var units = (await World.As(person).SendAsync(new ListAuthorUnitsQuery())).Select(static u => u.Id).ToList();
        Assert.Contains(World.World.S.Id, units);
        Assert.Contains(World.World.SDev.Id, units);
        Assert.Contains(World.World.AHr.Id, units);
        Assert.DoesNotContain(World.World.A.Id, units);
    }

    [Fact]
    public async Task A_unit_viewer_sees_the_units_where_their_position_grants_it_beside_an_organization_they_lead()
    {
        // The registrar of S also heads the HR division of A: both permissions count, each in its place.
        var person = World.World.AddPerson("both@example.com", (World.World.S, World.Registrar, true), (World.World.AHr, World.UnitViewer, false));
        var ofHr = await CreateAsync(submit: true, signers: [World.SignerA]);
        var ofA = (await World.As(World.RegistrarA).SendAsync(Create([World.SignerA], submit: true, unit: World.World.A.Id))).Ok();
        var ofS = (await World.As(World.SignerS).SendAsync(Create([World.SignerS], submit: true, unit: World.World.SDev.Id))).Ok();

        var listed = (await World.As(person).SendAsync(new ListDocumentsQuery())).Ok().Items.Select(static d => d.Id);

        Assert.Equal(new[] { ofHr, ofS }.Order(), listed.Order());
        await AssertHiddenAsync(person, ofA);
    }

    /// <summary>
    /// Asserts that a document does not exist for a person: its card, its file and every section of the register.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task AssertHiddenAsync(User user, Guid id)
    {
        var session = World.As(user);
        Assert.Equal(ErrorType.NotFound, (await session.SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await session.SendAsync(new GetDocumentFileQuery(id))).Failure());
        foreach (var scope in Enum.GetValues<DocumentScope>())
        {
            Assert.DoesNotContain((await session.SendAsync(new ListDocumentsQuery { Scope = scope })).Ok().Items, d => d.Id == id);
        }
    }

    /// <summary>
    /// Whether a person is admitted to organization A as a guest.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>Whether they are.</returns>
    private Task<bool> IsAdmittedAsync(User user)
        => World.World.Master.Participations.AsNoTracking().AnyAsync(p => p.UserId == user.Id && p.OrganizationId == World.World.A.Id && p.Admitted, Token);

    /// <summary>
    /// Sends a document for signing or withdraws it, as its author does on the card.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The status.</param>
    /// <returns>A task.</returns>
    private async Task SetStatusAsync(Guid id, DocumentStatus status)
        => Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, status))).IsSuccess);

    /// <summary>
    /// Saves a document as its author with another route.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="submit">Whether to send it for signing after saving.</param>
    /// <param name="signers">The signers in route order.</param>
    /// <returns>The result.</returns>
    private Task<Result> SaveAsync(Guid id, bool submit, params User[] signers) => SaveAsync(id, submit, signers, file: null);

    /// <summary>
    /// Saves a document as its author with another route and file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="submit">Whether to send it for signing after saving.</param>
    /// <param name="signers">The signers in route order.</param>
    /// <param name="file">The new file, or <see langword="null"/> to keep it.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SaveAsync(Guid id, bool submit, User[] signers, FileUpload? file)
        => await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence([.. signers.Select(static s => s.Id)]), Cades, submit, file));
}
