using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The regular check of the stored files of filed documents.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentIntegrityTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Whole_files_are_recorded_once_and_checked_again_after_the_interval()
    {
        var id = await FiledAsync();

        Assert.Equal(0, await CheckAsync());
        var first = await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token);
        Assert.Equal((id, null), (first.DocumentId, first.Failure));

        Pass(TimeSpan.FromDays(1));
        _ = await CheckAsync();
        Assert.Equal(first.CheckedAt, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).CheckedAt);
        Pass(TimeSpan.FromDays(30));
        _ = await CheckAsync();
        Assert.Equal(World.Clock.Now, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).CheckedAt);
    }

    [Theory]
    [InlineData(false, IntegrityFailure.FileChanged)]
    [InlineData(true, IntegrityFailure.FileMissing)]
    public async Task A_changed_or_missing_file_is_told_until_somebody_acknowledges_it(bool isMissing, IntegrityFailure expected)
    {
        var id = await FiledAsync();
        var key = await KeyAsync(id);
        if (isMissing)
        {
            _ = World.Files.Stored.Remove(key);
        }
        else
        {
            World.Files.Stored[key] = "інший вміст"u8.ToArray();
        }

        Assert.Equal(1, await CheckAsync());
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
        var item = Assert.Single((await Member(Keeper).SendAsync(new ListIntegrityChecksQuery())).Documents.Items);
        Assert.Equal((id, expected, null), (item.DocumentId, item.Failure, item.AcknowledgedAt));

        Assert.True((await Member(Keeper).SendAsync(new AcknowledgeIntegrityFailureCommand(id))).IsSuccess);
        Assert.Equal(0, await CheckAsync());

        // The same failure found again is neither told nor asked about anew.
        Pass(TimeSpan.FromDays(31));
        Assert.Equal(0, await CheckAsync());
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
    }

    [Fact]
    public async Task A_changed_signature_is_found_too()
    {
        var id = await FiledAsync();
        var key = await Dated.DocumentSignatures.Where(s => s.DocumentId == id).Select(static s => s.File.StorageKey).SingleAsync(Token);
        World.Files.Stored[key] = "інший підпис"u8.ToArray();

        Assert.Equal(1, await CheckAsync());
        Assert.Equal(IntegrityFailure.SignatureChanged, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).Failure);
    }

    [Fact]
    public void A_failure_that_is_over_and_comes_back_is_new()
    {
        var check = new DocumentIntegrityCheck(Guid.NewGuid());

        Assert.True(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start));
        Assert.True(check.Acknowledge(Guid.NewGuid(), DocumentWorld.Start));
        Assert.False(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start.AddDays(1)));
        Assert.False(check.Record(null, null, DocumentWorld.Start.AddDays(2)));
        Assert.True(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start.AddDays(3)));
        Assert.Null(check.AcknowledgedAt);
    }

    /// <summary>
    /// A signed document in a case.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> FiledAsync()
    {
        var id = await SignedAsync();
        await FileAsync(id, await OpenCaseAsync());
        return id;
    }

    /// <summary>
    /// One round of the check.
    /// </summary>
    /// <returns>How many failures nobody acknowledged.</returns>
    private Task<int> CheckAsync() => Member(Keeper).Get<DocumentIntegrity>().RunAsync(Token);
}
