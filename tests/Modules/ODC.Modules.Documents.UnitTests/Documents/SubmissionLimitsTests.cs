using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Review R4-C04: the limit of sending one document was no limit for whoever made a new one each time. One person sends
/// so many documents and asks one signer so many times, whatever the documents.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SubmissionLimitsTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task New_documents_do_not_renew_the_budget_of_their_author()
    {
        World.RateLimits.Submissions = 2;
        var author = World.As(World.AuthorA);
        var draft = await CreateAsync(submit: false, signers: [World.SignerS]);
        await CreateAsync(submit: true, signers: [World.SignerA]);
        await CreateAsync(submit: true, signers: [World.SignerA2]);
        var told = World.NotificationEvents.Received.Count;
        var stored = World.Files.Stored.Count;

        // Every way of sending counts alike: a new document, the card and the edit form.
        var created = await author.SendAsync(Create([World.SignerS], submit: true));
        Assert.Equal((ErrorType.TooManyRequests, "too_many_requests"), (created.Failure(), created.Error?.Code));
        Assert.InRange(created.Error!.RetryAfter!.Value, TimeSpan.FromTicks(1), TimeSpan.FromHours(1));
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(await SendingAsync(draft))).Failure());
        var update = new UpdateDocumentCommand(draft, await RevisionAsync(draft), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerS.Id), Cades, true, null);
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(update)).Failure());

        Assert.Equal(told, World.NotificationEvents.Received.Count);
        Assert.Equal(stored, World.Files.Stored.Count);
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, draft)).Status);

        // Drafts are still saved, and another person sends as usual.
        Assert.True((await author.SendAsync(update with { Submit = false })).IsSuccess);
        Assert.True((await World.As(World.SignerA).SendAsync(Create([World.SignerS], submit: true))).IsSuccess);
    }

    [Fact]
    public async Task One_signer_is_asked_so_many_times_by_one_author_while_the_others_are_asked_as_usual()
    {
        World.RateLimits.SignatureRequests = 2;
        var author = World.As(World.AuthorA);
        await CreateAsync(submit: true, signers: [World.SignerA2]);
        await CreateAsync(submit: true, signers: [World.SignerA2, World.SignerA]);

        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(Create([World.SignerA2], submit: true))).Failure());
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(Create([World.SignerS, World.SignerA2], submit: true))).Failure());
        var draft = await CreateAsync(submit: false, signers: [World.SignerA2]);
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(await SendingAsync(draft))).Failure());

        Assert.True((await author.SendAsync(Create([World.SignerA], submit: true))).IsSuccess);
        Assert.True((await World.As(World.SignerA).SendAsync(Create([World.SignerA2], submit: true))).IsSuccess);
    }

    [Fact]
    public async Task A_save_refused_for_its_file_is_no_sending()
    {
        // Review R2-D04: the edit form counted the sending before it looked at the file, so one wrong file used up the
        // document's budget of the hour.
        World.RateLimits.DocumentSubmissions = 1;
        var author = World.As(World.AuthorA);
        var draft = await CreateAsync(submit: false, signers: [World.SignerA]);
        var update = new UpdateDocumentCommand(draft, await RevisionAsync(draft), "Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, true, null);

        // A type that is not taken, a content that is not its type's, malware.
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(update with { File = Upload("run.exe") })).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(update with { File = Upload("order.pdf", "no PDF at all") })).Failure());
        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Infected("Eicar-Signature");
        Assert.Equal(UploadScan.InfectedCode, (await author.SendAsync(update with { File = Upload("v2.pdf", "%PDF-1.4 v2") })).Error?.Code);
        World.Scanner.Answer = ScanResult.Clean;
        Assert.Equal(DocumentStatus.Draft, (await GetAsync(World.AuthorA, draft)).Status);

        // The one sending of the hour is still there.
        Assert.True((await author.SendAsync(await SendingAsync(draft))).IsSuccess);
    }

    [Fact]
    public async Task A_new_document_refused_for_its_file_is_no_sending_and_a_used_up_budget_has_no_file_scanned()
    {
        World.RateLimits.Submissions = 1;
        var author = World.As(World.AuthorA);
        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Infected("Eicar-Signature");
        Assert.Equal(UploadScan.InfectedCode, (await author.SendAsync(Create([World.SignerA], submit: true))).Error?.Code);
        World.Scanner.Answer = ScanResult.Clean;

        // The refused file took nothing: the one sending of the hour goes, the next one is refused before its file is
        // scanned or stored.
        Assert.True((await author.SendAsync(Create([World.SignerA], submit: true))).IsSuccess);
        var (scanned, stored) = (World.Scanner.Scanned.Count, World.Files.Stored.Count);
        Assert.Equal(ErrorType.TooManyRequests, (await author.SendAsync(Create([World.SignerA], submit: true))).Failure());
        Assert.Equal((scanned, stored), (World.Scanner.Scanned.Count, World.Files.Stored.Count));
    }

    [Fact]
    public void A_check_takes_nothing_and_tells_what_a_sending_would_meet()
    {
        var (person, document, signer) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using var limits = Limits(new DocumentRateLimitOptions { DocumentSubmissions = 1 });
        for (var i = 0; i < 5; i++)
        {
            Assert.True(limits.Check(person, document, [signer]).IsSuccess);
        }

        Assert.True(limits.Count(person, document, [signer]).IsSuccess);
        Assert.Equal(ErrorType.TooManyRequests, limits.Check(person, document, [signer]).Failure());
        Assert.Equal(ErrorType.TooManyRequests, limits.Count(person, document, [signer]).Failure());
    }

    [Fact]
    public void A_refused_sending_takes_nothing_from_any_budget()
    {
        var (person, asked) = (Guid.NewGuid(), Guid.NewGuid());
        using var limits = Limits(new DocumentRateLimitOptions { Submissions = 3, SignatureRequests = 1 });
        Assert.True(limits.Count(person, null, [asked]).IsSuccess);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(ErrorType.TooManyRequests, limits.Count(person, null, [Guid.NewGuid(), asked]).Failure());
        }

        Assert.True(limits.Count(person, null, [Guid.NewGuid()]).IsSuccess);
        Assert.True(limits.Count(person, null, [Guid.NewGuid()]).IsSuccess);
        Assert.Equal(ErrorType.TooManyRequests, limits.Count(person, null, [Guid.NewGuid()]).Failure());
    }

    [Fact]
    public void The_limits_of_a_day_hold_beside_those_of_an_hour()
    {
        var (person, signer) = (Guid.NewGuid(), Guid.NewGuid());
        using var byPerson = Limits(new DocumentRateLimitOptions { SubmissionsPerDay = 1 });
        Assert.True(byPerson.Count(person, null, [signer]).IsSuccess);
        var refused = byPerson.Count(person, null, [Guid.NewGuid()]);
        Assert.Equal(ErrorType.TooManyRequests, refused.Failure());
        Assert.InRange(refused.Error!.RetryAfter!.Value, TimeSpan.FromHours(1), TimeSpan.FromDays(1));

        using var bySigner = Limits(new DocumentRateLimitOptions { SignatureRequestsPerDay = 1 });
        Assert.True(bySigner.Count(person, null, [signer]).IsSuccess);
        Assert.Equal(ErrorType.TooManyRequests, bySigner.Count(person, null, [signer]).Failure());
        Assert.True(bySigner.Count(person, null, [Guid.NewGuid()]).IsSuccess);
    }

    [Fact]
    public void An_author_on_their_own_route_asks_nobody()
    {
        var person = Guid.NewGuid();
        using var limits = Limits(new DocumentRateLimitOptions { SignatureRequests = 1 });

        Assert.True(limits.Count(person, null, [person]).IsSuccess);
        Assert.True(limits.Count(person, null, [person]).IsSuccess);
    }

    [Fact]
    public void Whoever_sends_every_document_to_one_signer_meets_the_limit_of_sending_first()
    {
        // Review R4-D04: 30 requests to one signer an hour stopped a records clerk at half of the 60 documents an hour.
        var defaults = new DocumentRateLimitOptions();
        Assert.True(defaults.SignatureRequests >= defaults.Submissions);

        var (person, head) = (Guid.NewGuid(), Guid.NewGuid());
        using var limits = Limits(defaults);
        for (var sent = 0; sent < defaults.Submissions; sent++)
        {
            Assert.True(limits.Count(person, null, [head]).IsSuccess);
        }

        var refused = limits.Count(person, null, [head]);
        Assert.Equal(ErrorType.TooManyRequests, refused.Failure());
        Assert.StartsWith("Ви надіслали на підпис забагато документів", refused.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_server_admits_its_share()
    {
        var person = Guid.NewGuid();
        using var limits = Limits(new DocumentRateLimitOptions { Submissions = 4 }, servers: 2);

        Assert.True(limits.Count(person, null, [Guid.NewGuid()]).IsSuccess);
        Assert.True(limits.Count(person, null, [Guid.NewGuid()]).IsSuccess);
        Assert.Equal(ErrorType.TooManyRequests, limits.Count(person, null, [Guid.NewGuid()]).Failure());
    }

    /// <summary>
    /// The counts of one server.
    /// </summary>
    /// <param name="options">The limits of the cabinet.</param>
    /// <param name="servers">How many servers the cabinet runs on.</param>
    /// <returns>The counts.</returns>
    private static SubmissionLimits Limits(DocumentRateLimitOptions options, int servers = 1)
        => new(Options.Create(options), Options.Create(new OrganizationOptions { Servers = servers }));
}
