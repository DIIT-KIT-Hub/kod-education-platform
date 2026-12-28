using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The common steps of the document tests: a fresh <see cref="DocumentWorld"/> per test and helpers that create, submit
/// and sign documents through the real pipeline.
/// </summary>
public abstract class DocumentTestBase : IDisposable
{
    /// <summary>
    /// The signature most tests ask for: CAdES, detached, B-LT.
    /// </summary>
    internal static readonly SignatureChoiceDto Cades = Profile(SignatureFormat.CAdES);

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentTestBase"/> class on an emptied PostgreSQL test database
    /// (documents keep their file as a complex property, which the in-memory provider cannot load).
    /// </summary>
    /// <param name="database">The test database of the class.</param>
    private protected DocumentTestBase(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        World = new DocumentWorld(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cabinet of the test.
    /// </summary>
    internal DocumentWorld World { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        World.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Builds an uploaded file.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <param name="text">The content.</param>
    /// <param name="length">The reported length (the real one when null).</param>
    /// <returns>The upload.</returns>
    internal static FileUpload Upload(string name = "order.pdf", string text = "%PDF-1.4 document", long? length = null)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new FileUpload(new MemoryStream(bytes), name, "application/octet-stream", length ?? bytes.Length);
    }

    /// <summary>
    /// The profile of a route that signs in a format (detached for CAdES, enveloped for the others), at its default level.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The profile.</returns>
    internal static SignatureChoiceDto Profile(SignatureFormat format)
        => new(format, SignatureChain.PackagingOf(format, SignaturePackaging.Detached), SignatureChain.DefaultLevelOf(format));

    /// <summary>
    /// Builds the command that creates a document.
    /// </summary>
    /// <param name="signers">The signers in route order.</param>
    /// <param name="submit">Whether to send it for signing at once.</param>
    /// <param name="parallel">Whether everyone signs on one stage (else one after another).</param>
    /// <param name="file">The file (a PDF by default).</param>
    /// <param name="unit">The unit (the HR division of A by default).</param>
    /// <param name="title">The title.</param>
    /// <param name="format">The signature format of the route.</param>
    /// <returns>The command.</returns>
    internal CreateDocumentCommand Create(
        IReadOnlyList<User> signers,
        bool submit = false,
        bool parallel = false,
        FileUpload? file = null,
        Guid? unit = null,
        string title = "Наказ про відпустки",
        SignatureFormat format = SignatureFormat.CAdES)
        => new(title, "Опис", BuiltInDocumentTypes.Order, unit ?? World.World.AHr.Id, RouteOf.Signers(parallel, [.. signers.Select(static s => s.Id)]), Profile(format), submit, file ?? Upload());

    /// <summary>
    /// Creates a document as the author of A and returns it.
    /// </summary>
    /// <param name="submit">Whether to send it for signing at once.</param>
    /// <param name="parallel">Whether everyone signs on one stage (else one after another).</param>
    /// <param name="format">The signature format of the route.</param>
    /// <param name="signers">The signers (SignerA, then SignerA2, by default).</param>
    /// <returns>The identifier.</returns>
    internal async Task<Guid> CreateAsync(bool submit = true, bool parallel = false, SignatureFormat format = SignatureFormat.CAdES, params User[] signers)
    {
        var route = signers.Length > 0 ? signers : [World.SignerA, World.SignerA2];
        return (await World.As(World.AuthorA).SendAsync(Create(route, submit, parallel, format: format))).Ok();
    }

    /// <summary>
    /// Signs a document as a signer (a CAdES signature by default). A cumulative signature is added to the newest one.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="format">The format.</param>
    /// <param name="serials">The serial numbers in the signature file (the signer's own last); the signer's e-mail when empty.</param>
    /// <param name="baseSignatureId">The signature the new one is added to (the newest one when null and cumulative).</param>
    /// <returns>The result.</returns>
    internal async Task<Result<Guid>> SignAsync(
        User signer,
        Guid documentId,
        SignatureFormat format = SignatureFormat.CAdES,
        string[]? serials = null,
        Guid? baseSignatureId = null)
    {
        var details = (await World.As(signer).SendAsync(new GetDocumentQuery(documentId))).Ok();
        var latest = baseSignatureId ?? details.CombinedSignatureId;
        var previous = details.Signatures.Select(static s => s.Certificate.SerialNumber).ToArray();
        var content = serials ?? (SignatureChain.IsCumulative(format) && latest is not null ? [.. previous, signer.Email!] : [signer.Email!]);
        var bytes = DocumentWorld.ScriptedSignatureVerifier.File(content);
        return await World.As(signer).SendAsync(new AddSignatureCommand(
            documentId,
            format,
            SignatureChain.PackagingOf(format, SignaturePackaging.Detached),
            SignatureChain.DefaultLevelOf(format),
            KeyMediaType.File,
            new FileUpload(new MemoryStream(bytes), "signature.p7s", "application/pkcs7-signature", bytes.Length),
            SignatureChain.IsCumulative(format) ? latest : null));
    }

    /// <summary>
    /// Reads a document as a user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="documentId">The document.</param>
    /// <returns>The details.</returns>
    internal async Task<DocumentDetailsDto> GetAsync(User user, Guid documentId)
        => (await World.As(user).SendAsync(new GetDocumentQuery(documentId))).Ok();

    /// <summary>
    /// Reads the revision a change of a document or an annex has to name now.
    /// </summary>
    /// <param name="documentId">The document or the annex.</param>
    /// <returns>The revision.</returns>
    internal Task<int> RevisionAsync(Guid documentId)
        => World.Db.Documents.IgnoreAutoIncludes().Where(d => d.Id == documentId).Select(static d => d.Revision).SingleAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// Builds the command that sends a saved document along its route as it is now, its annexes included.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <returns>The command, naming the revisions of the document and its annexes.</returns>
    internal async Task<ChangeDocumentStatusCommand> SendingAsync(Guid documentId)
    {
        var annexes = await World.Db.Documents.IgnoreAutoIncludes()
            .Where(d => d.PackageId == documentId)
            .OrderBy(static d => d.PackageOrder)
            .Select(static d => new { d.Id, d.Revision })
            .ToListAsync(TestContext.Current.CancellationToken);
        return new(documentId, DocumentStatus.InSigning, await RevisionAsync(documentId), annexes.ConvertAll(static a => new AnnexRevision(a.Id, a.Revision)));
    }

    /// <summary>
    /// Asserts that of commands sent at the same moment, with room for one, exactly one succeeded and every other met the
    /// limit.
    /// </summary>
    /// <typeparam name="T">What a command answers.</typeparam>
    /// <param name="results">The answers.</param>
    /// <param name="code">The error code of the limit.</param>
    private protected static void AssertOneFits<T>(IReadOnlyCollection<Result<T>> results, string code)
    {
        Assert.All(results.Where(static r => !r.IsSuccess), r => Assert.Equal((ErrorType.Validation, code), (r.Error!.Type, r.Error.Code)));
        Assert.Single(results, static r => r.IsSuccess);
    }

    /// <summary>
    /// Sends eight commands of a person at the same moment, each a request of its own with contexts of its own.
    /// </summary>
    /// <typeparam name="T">What a command answers.</typeparam>
    /// <param name="user">The person.</param>
    /// <param name="command">Makes the command of a number from zero.</param>
    /// <returns>The answers.</returns>
    private protected async Task<IReadOnlyList<Result<T>>> SendAtOnceAsync<T>(User user, Func<int, IRequest<Result<T>>> command)
    {
        var contexts = Enumerable.Range(0, 8).Select(_ => World.OpenContext()).ToList();
        try
        {
            var sessions = contexts.ConvertAll(context => World.As(user, context));
            return await Task.WhenAll(sessions.Select((session, i) => session.SendAsync(command(i))));
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// Adds rows of the organization past the slices, to fill a list up to its limit.
    /// </summary>
    /// <typeparam name="T">The entity.</typeparam>
    /// <param name="rows">The rows.</param>
    /// <returns>A task.</returns>
    private protected async Task FillAsync<T>(IEnumerable<T> rows)
        where T : class
    {
        await using var db = World.OpenContext();
        db.AddRange(rows);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
