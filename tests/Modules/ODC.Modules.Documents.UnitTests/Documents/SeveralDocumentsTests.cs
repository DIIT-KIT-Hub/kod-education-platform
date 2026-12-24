using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Acting on several documents from the register: what the list tells of each one, and the limits fifty documents taken one
/// after another meet.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SeveralDocumentsTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// How many documents the client takes at once (`maxSelected` in the client's `lib/selection.ts`).
    /// </summary>
    private const int Several = 50;

    /// <summary>
    /// The most messages one signature sends to the providers: the status of the certificate, the time-stamps and the
    /// validation data.
    /// </summary>
    private const int MessagesPerSignature = 8;

    [Fact]
    public async Task The_list_tells_what_may_be_done_with_each_document_and_when_it_was_sent()
    {
        var toApprove = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)));
        var toSign = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)));
        var toRead = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Acknowledge)));

        var rows = await RowsAsync(World.As(World.SignerA), DocumentScope.AwaitingMe);

        Assert.Equal(3, rows.Count);
        Assert.All(rows.Values, static row => Assert.True(row.CanAct));
        Assert.Equal((ParticipantRole.Approve, ParticipantRole.Sign, ParticipantRole.Acknowledge), (rows[toApprove].AwaitedRole, rows[toSign].AwaitedRole, rows[toRead].AwaitedRole));

        // The moment of the row is the one a decision must name.
        Assert.Equal((await GetAsync(World.SignerA, toApprove)).SubmittedAt, rows[toApprove].SubmittedAt);
        Assert.True((await World.As(World.SignerA).SendAsync(new ApproveDocumentCommand(toApprove, rows[toApprove].SubmittedAt!.Value, null))).IsSuccess);
        Assert.DoesNotContain(toApprove, (await RowsAsync(World.As(World.SignerA), DocumentScope.AwaitingMe)).Keys);
    }

    [Fact]
    public async Task A_document_that_waits_for_somebody_else_offers_nothing()
    {
        var id = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)), RouteOf.Stage((World.SignerA2.Id, ParticipantRole.Sign)));

        Assert.False((await RowsAsync(World.As(World.AuthorA), DocumentScope.Authored))[id].CanAct);

        // The stage of the second person has not opened yet.
        Assert.False((await RowsAsync(World.As(World.SignerA2), DocumentScope.Involved))[id].CanAct);
    }

    [Fact]
    public async Task Without_the_permission_to_sign_a_signature_is_not_offered_as_on_the_card()
    {
        var toSign = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Sign)));
        var toApprove = await SendAsync(RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)));
        var viewer = World.As(World.SignerA, permissions: new HashSet<string> { Permissions.Documents.View });

        var rows = await RowsAsync(viewer, DocumentScope.AwaitingMe);

        Assert.Equal((ParticipantRole.Sign, false), (rows[toSign].AwaitedRole, rows[toSign].CanAct));
        Assert.True(rows[toApprove].CanAct);
    }

    [Theory]
    [InlineData("approval", DocumentRateLimitPolicies.DocumentDecisions)]
    [InlineData("acknowledgement", DocumentRateLimitPolicies.DocumentDecisions)]
    [InlineData("signatures", DocumentRateLimitPolicies.DocumentSignatures)]
    public async Task Fifty_documents_one_after_another_pass_and_two_at_once_do_not(string action, string policy)
    {
        await using var pipeline = new RealPipeline();
        var endpoint = pipeline.Endpoints().Single(e =>
            e.RoutePattern.RawText!.Contains("/documents/{", StringComparison.Ordinal)
            && e.RoutePattern.RawText.TrimEnd('/').EndsWith($"/{action}", StringComparison.Ordinal)
            && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);
        Assert.Equal(policy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);

        var partition = PersonRateLimits.AtOnce(Request(), policy, 1);
        await using var limiter = partition.Factory(partition.PartitionKey);
        for (var i = 0; i < Several; i++)
        {
            using var lease = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
            Assert.True(lease.IsAcquired);
        }

        using var first = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
        using var second = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
        Assert.True(first.IsAcquired);
        Assert.False(second.IsAcquired);
    }

    [Fact]
    public async Task The_messages_to_the_providers_for_fifty_signatures_fit_the_limit_of_a_minute()
    {
        var partition = PersonRateLimits.Within(Request(), SigningRateLimitPolicies.EuSignProxy, new SigningRateLimitOptions().EuSignProxy, TimeSpan.FromMinutes(1));
        await using var limiter = partition.Factory(partition.PartitionKey);

        for (var i = 0; i < Several * MessagesPerSignature; i++)
        {
            using var lease = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
            Assert.True(lease.IsAcquired);
        }
    }

    /// <summary>
    /// A request of a signed-in person.
    /// </summary>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request()
    {
        // The limits of time are shared among the servers, whose number is a setting.
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "Jwt")),
            RequestServices = new ServiceCollection().AddOptions().BuildServiceProvider(),
        };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        return context;
    }

    /// <summary>
    /// The rows of a section of the register.
    /// </summary>
    /// <param name="session">The person's services.</param>
    /// <param name="scope">The section.</param>
    /// <returns>The rows by the document.</returns>
    private static async Task<Dictionary<Guid, DocumentListItemDto>> RowsAsync(DocumentWorld.Session session, DocumentScope scope)
        => (await session.SendAsync(new ListDocumentsQuery { Scope = scope })).Ok().Items.ToDictionary(static row => row.Id);

    /// <summary>
    /// Registers a document of the author of A and sends it along a route.
    /// </summary>
    /// <param name="stages">The stages.</param>
    /// <returns>The identifier.</returns>
    private async Task<Guid> SendAsync(params RouteStage[] stages)
        => (await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()))).Ok();
}
