using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;
using ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;
using ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// A document with an annex before a substitute, the people of a group and a replaced participant: whatever happens to the
/// route happens to every document of the package.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class PackageActingTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Today in Kyiv time on the clock of the world.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public async Task A_substitute_approves_the_document_with_its_annex()
    {
        await AbsentAsync(World.SignerA, World.SignerA2);
        var (main, annex) = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)));
        var row = Assert.Single((await Member(World.SignerA2).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe })).Ok().Items);
        Assert.Equal(main, row.Id);

        await ApproveAsync(World.SignerA2, main);

        foreach (var id in new[] { main, annex })
        {
            var step = Assert.Single(await StepsAsync(id));
            Assert.Equal((World.SignerA.Id, SignerStatus.Approved, (Guid?)World.SignerA2.Id), (step.UserId, step.Status, step.ActedById));
        }
    }

    [Fact]
    public async Task A_substitute_signs_the_annex_as_well_as_the_document()
    {
        await AbsentAsync(World.SignerA, World.SignerA2);
        var (main, annex) = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)));

        await SignOneAsync(World.SignerA2, main);
        await SignOneAsync(World.SignerA2, annex);

        Assert.Equal(DocumentStatus.Signed, (await ReadAsync(World.AuthorA, main)).Status);
        var signatures = await World.Db.Set<DocumentSignature>().AsNoTracking().ToListAsync(Token);
        Assert.Equal(2, signatures.Count);
        Assert.All(signatures, s => Assert.Equal((World.SignerA2.Id, (Guid?)World.SignerA.Id), (s.UserId, s.ActedForUserId)));
    }

    [Fact]
    public async Task One_of_a_group_decides_for_the_others_on_every_document()
    {
        var group = (await Member(World.RegistrarA).SendAsync(new CreateSignerGroupCommand("Бухгалтерія", [World.SignerA.Id, World.SignerA2.Id]))).Ok();
        var address = new RouteAddress(RouteSourceKind.Group, group, null, string.Empty);
        var (main, annex) = await SendAsync(new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, address)]));

        await ApproveAsync(World.SignerA2, main);

        foreach (var id in new[] { main, annex })
        {
            var steps = (await StepsAsync(id)).ToDictionary(static s => s.UserId, static s => s.Status);
            Assert.Equal((2, SignerStatus.Approved, SignerStatus.Superseded), (steps.Count, steps[World.SignerA2.Id], steps[World.SignerA.Id]));
        }
    }

    [Fact]
    public async Task A_participant_is_replaced_on_the_whole_package_or_not_at_all()
    {
        var route = new[] { RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)), RouteOf.Stage((World.SignerS.Id, ParticipantRole.Sign)) };
        var (begun, left) = await SendAsync(route);
        await SignOneAsync(World.SignerA, begun);
        var (main, annex) = await SendAsync(route);

        var preview = (await Member(World.RegistrarA).SendAsync(new PreviewReassignmentQuery { FromId = World.SignerA.Id, ToId = World.SignerA2.Id })).Ok();
        var obstacles = preview.Items.ToDictionary(static d => d.Id, static d => d.Obstacle);
        Assert.Equal(2, obstacles.Count);
        Assert.Equal(ReassignmentObstacle.PartlySigned, obstacles[begun]);
        Assert.Null(obstacles[main]);
        Assert.Equal(new ReassignmentResultDto(1, 1, 0), (await Member(World.RegistrarA).SendAsync(new ReassignDocumentsCommand(World.SignerA.Id, World.SignerA2.Id))).Ok());

        foreach (var id in new[] { main, annex })
        {
            Assert.Equal([World.SignerA2.Id, World.SignerS.Id], (await StepsAsync(id)).Select(static s => s.UserId));
        }

        Assert.Equal([World.SignerA.Id, World.SignerS.Id], (await StepsAsync(left)).Select(static s => s.UserId));
    }

    /// <summary>
    /// Records an absence that begins today.
    /// </summary>
    /// <param name="member">Who is away.</param>
    /// <param name="substitute">Who acts for them.</param>
    /// <returns>A task.</returns>
    private async Task AbsentAsync(User member, User substitute)
        => (await Member(member).SendAsync(new RecordAbsenceCommand(member.Id, substitute.Id, Today, Today.AddDays(3), null))).Ok();

    /// <summary>
    /// Registers a document with one annex and sends it.
    /// </summary>
    /// <param name="stages">The route.</param>
    /// <returns>The document and its annex.</returns>
    private async Task<(Guid Main, Guid Annex)> SendAsync(params RouteStage[] stages)
    {
        var main = (await Member(World.AuthorA).SendAsync(Create([], submit: false) with { Stages = stages })).Ok();
        var annex = (await Member(World.AuthorA).SendAsync(new AddAnnexCommand(main, Upload("annex.pdf", $"%PDF-1.4 {Guid.NewGuid()}")))).Ok();
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(main, DocumentStatus.InSigning))).IsSuccess);
        return (main, annex);
    }

    /// <summary>
    /// Approves a document as somebody who sees it.
    /// </summary>
    /// <param name="user">Who approves.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task ApproveAsync(User user, Guid id)
    {
        var sent = (await ReadAsync(user, id)).SubmittedAt!.Value;
        Assert.True((await Member(user).SendAsync(new ApproveDocumentCommand(id, sent, null))).IsSuccess);
    }

    /// <summary>
    /// Signs one document of a package, as the signing window does with each of them.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task SignOneAsync(User signer, Guid id)
    {
        var card = await ReadAsync(signer, id);
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File([.. card.Signatures.Select(static s => s.Certificate.SerialNumber), signer.Email!]);
        var signed = await Member(signer).SendAsync(new AddSignatureCommand(
            id,
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            SignatureChain.DefaultLevelOf(SignatureFormat.CAdES),
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "signature.p7s", "application/pkcs7-signature", bytes.Length),
            card.CombinedSignatureId));
        signed.Ok();
    }

    /// <summary>
    /// Reads a document as a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="id">The document.</param>
    /// <returns>The details.</returns>
    private async Task<DocumentDetailsDto> ReadAsync(User user, Guid id) => (await Member(user).SendAsync(new GetDocumentQuery(id))).Ok();

    /// <summary>
    /// The steps of a document's route in their order.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The steps.</returns>
    private Task<List<DocumentSigner>> StepsAsync(Guid id)
        => World.Db.DocumentSigners.AsNoTracking().Where(s => s.DocumentId == id).OrderBy(static s => s.Order).ToListAsync(Token);
}
