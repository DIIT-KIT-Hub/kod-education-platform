using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// What the tests of the register, the history, the views and the comments share: a context that writes the moments of
/// creation by the test clock, as the cabinet does (the world's own context leaves them empty).
/// </summary>
public abstract class DocumentCardTestBase : DocumentTestBase, IAsyncDisposable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCardTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected DocumentCardTestBase(PostgresDatabase database)
        : base(database)
        => Dated = World.OpenContext(new AuditableEntityInterceptor(World.Clock));

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the context that dates what it writes.
    /// </summary>
    private protected OrganizationDbContext Dated { get; }

    /// <summary>
    /// Closes the context and the world.
    /// </summary>
    /// <returns>A task.</returns>
    public virtual async ValueTask DisposeAsync()
    {
        await Dated.DisposeAsync();
        World.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// A person at work in organization A.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>Their session.</returns>
    private protected DocumentWorld.Session Member(User user)
    {
        Dated.ChangeTracker.Clear();
        return World.As(user, Dated);
    }

    /// <summary>
    /// A person let into organization A as a guest.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>Their session.</returns>
    private protected DocumentWorld.Session Guest(User user)
    {
        Dated.ChangeTracker.Clear();
        return World.As(user, Dated, OrganizationPermissions.Participant, OrganizationAccess.Guest);
    }

    /// <summary>
    /// Registers a document of author A at the clock's moment.
    /// </summary>
    /// <param name="submit">Whether to send it at once.</param>
    /// <param name="signers">The route (signers A and A2 when none is given).</param>
    /// <returns>The document.</returns>
    private protected async Task<Guid> RegisterAsync(bool submit = true, params User[] signers)
    {
        User[] route = signers.Length > 0 ? signers : [World.SignerA, World.SignerA2];
        return (await Member(World.AuthorA).SendAsync(Create(route, submit))).Ok();
    }

    /// <summary>
    /// Refuses to sign a document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="signer">Who refuses.</param>
    /// <returns>A task.</returns>
    private protected async Task RefuseAsync(Guid id, User signer)
        => Assert.True((await Member(signer).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);

    /// <summary>
    /// Saves another title and route of a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="title">The title.</param>
    /// <param name="submit">Whether to send it.</param>
    /// <param name="signers">The route.</param>
    /// <returns>A task.</returns>
    private protected async Task CorrectAsync(Guid id, string title, bool submit, params User[] signers)
    {
        var saved = await Member(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), title, null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Sequence([.. signers.Select(static s => s.Id)]), Cades, submit, null, AnnexRevisions: (await SendingAsync(id)).AnnexRevisions));
        Assert.True(saved.IsSuccess, saved.Error?.Message);
    }

    /// <summary>
    /// Lets time pass.
    /// </summary>
    /// <param name="time">How much.</param>
    private protected void Pass(TimeSpan time) => World.Clock.Now += time;
}
