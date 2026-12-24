using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The verification protocol: what the server established about every signature, told only from what it kept.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentVerificationProtocolTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A signing time.
    /// </summary>
    private static readonly DateTimeOffset Moment = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Whoever_sees_the_document_reads_the_evidence_of_its_signatures()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);
        (await SignAsync(World.SignerA, id)).Ok();
        var document = await GetAsync(World.AuthorA, id);

        foreach (var session in new[] { Member(World.AuthorA), Guest(World.SignerB) })
        {
            var protocol = (await session.SendAsync(new GetDocumentVerificationQuery(id))).Ok();

            Assert.Equal((document.RegistrationNumber, document.File.Sha256), (protocol.RegistrationNumber, protocol.File.Sha256));
            Assert.Empty(protocol.AnnulledSignatures);
            var evidence = Assert.Single(protocol.Signatures);
            Assert.Equal((World.SignerA.FullName, SignatureCheck.Server, SigningTimeSource.TimeStamp), (evidence.UserName, evidence.Check, evidence.TimeSource));
            Assert.Equal(document.File.Sha256, evidence.SignedFileSha256);
            Assert.NotNull(evidence.ReceivedAt);
        }

        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDocumentVerificationQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetDocumentVerificationQuery(Guid.CreateVersion7()))).Failure());
    }

    [Fact]
    public async Task An_annulled_signature_keeps_its_evidence_apart()
    {
        var id = await RegisterAsync();
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(id, World.SignerA2);
        await CorrectAsync(id, "Інша назва", submit: true, World.SignerA2);

        var protocol = (await Member(World.AuthorA).SendAsync(new GetDocumentVerificationQuery(id))).Ok();

        Assert.Empty(protocol.Signatures);
        var annulled = Assert.Single(protocol.AnnulledSignatures);
        Assert.Equal((AnnulmentReason.RouteChanged, true), (annulled.AnnulmentReason, annulled.AnnulledAt.HasValue));
        Assert.Null(annulled.ReceivedAt);
    }

    [Theory]
    [InlineData(SignatureCheck.Server, "B-LT", 0, SigningTimeSource.TimeStamp)]
    [InlineData(SignatureCheck.Server, "T", null, SigningTimeSource.TimeStamp)]
    [InlineData(SignatureCheck.Server, "BES", 0, SigningTimeSource.Receipt)]
    [InlineData(SignatureCheck.Server, "B-B", 30, SigningTimeSource.SignatureAttribute)]
    [InlineData(SignatureCheck.Server, "BES", null, SigningTimeSource.Unknown)]
    [InlineData(SignatureCheck.Server, null, 0, SigningTimeSource.Unknown)]
    [InlineData(SignatureCheck.Library, "B-LT", 0, SigningTimeSource.Unknown)]
    public void The_source_of_the_time_is_told_only_when_the_evidence_tells_it(SignatureCheck check, string? level, int? secondsToReceipt, SigningTimeSource expected)
    {
        DateTimeOffset? received = secondsToReceipt is { } seconds ? Moment.AddSeconds(seconds) : null;

        Assert.Equal(expected, GetDocumentVerificationHandler.SourceOf(check, level, Moment, received));
    }
}
