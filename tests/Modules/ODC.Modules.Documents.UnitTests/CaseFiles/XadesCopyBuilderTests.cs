using System.Text;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The long-term copies of standalone XAdES files: validation data and an archive time-stamp go in between the characters of the
/// original, which all stay; a renewal covers the time-stamp before; whatever was changed on the way is refused.
/// </summary>
public sealed class XadesCopyBuilderTests : IDisposable
{
    /// <summary>
    /// The signed document.
    /// </summary>
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("Договір № 7");

    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = DocumentWorld.Start;

    /// <summary>
    /// The people, the service and the answers.
    /// </summary>
    private readonly CopyWorld _world = new(Now);

    /// <summary>
    /// The builder.
    /// </summary>
    private readonly XadesCopyBuilder _builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesCopyBuilderTests"/> class.
    /// </summary>
    public XadesCopyBuilderTests()
    {
        var verifier = _world.Verifier;
        _builder = new XadesCopyBuilder(verifier, verifier, _world.Trust, new NoNationalLibrary(), _world.Xml, new DocumentWorld.ManualClock(Now));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_signature_gets_data_and_a_stamp_and_every_renewal_another_one(bool enveloping, bool stamped)
    {
        var original = File(enveloping, stamped);
        var current = original;
        var first = await _builder.ReadAsync(current, Token());
        Assert.Equal((0, 1, null), (first.StampCount, first.StampsNeeded, first.Failure));
        Assert.All(first.Subjects, static s => Assert.False(s.IsCovered));

        for (var count = 1; count <= 3; count++)
        {
            var outcome = await ExtendAsync(current);

            Assert.True(await _builder.CheckAsync(current, outcome.Content!, Content, outcome.Stamp!, Token()));
            var reading = await _builder.ReadAsync(outcome.Content!, Token());
            Assert.Equal((count, 1, null), (reading.StampCount, reading.StampsNeeded, reading.Failure));
            Assert.Equal(2, reading.Subjects.Count);
            Assert.Equal(_world.Service.Thumbprint, Assert.Single(reading.NewestStamps).Certificate.Thumbprint);
            Assert.All(reading.Subjects, static s => Assert.True(s.IsCovered));
            current = outcome.Content!;
        }

        // Without what was put in, the last copy is the original: nothing else was written again.
        Assert.Equal(Encoding.UTF8.GetString(original), Without(Encoding.UTF8.GetString(original), Encoding.UTF8.GetString(current)));
    }

    [Fact]
    public async Task A_renewal_covers_the_stamp_before_it()
    {
        var original = File();
        var first = await ExtendAsync(original);
        var second = await ExtendAsync(first.Content!);
        var earlier = Convert.ToBase64String(first.Stamp!.Token!);
        var other = Convert.ToBase64String(TimeStamps.Token("інше"u8.ToArray(), _world.Service, Now));

        // The first time-stamp replaced in both files: the second one tells.
        Assert.True(await _builder.CheckAsync(first.Content!, second.Content!, Content, second.Stamp!, Token()));
        Assert.False(await _builder.CheckAsync(Replaced(first.Content!, earlier, other), Replaced(second.Content!, earlier, other), Content, second.Stamp!, Token()));

        // Two renewals at once are not one.
        Assert.False(await _builder.CheckAsync(original, second.Content!, Content, second.Stamp!, Token()));
    }

    [Fact]
    public async Task A_changed_copy_is_refused()
    {
        var original = File(stamped: true);
        var outcome = await ExtendAsync(original);
        var copy = outcome.Content!;
        var text = Encoding.UTF8.GetString(copy);
        var token = Convert.ToBase64String(outcome.Stamp!.Token!);
        Task<bool> Check(string changed) => _builder.CheckAsync(original, Encoding.UTF8.GetBytes(changed), Content, outcome.Stamp!, Token());

        Assert.True(await Check(text));

        // The signed document, the signing time, the signature time-stamp taken out, the token of another thing.
        Assert.False(await _builder.CheckAsync(original, copy, "інший"u8.ToArray(), outcome.Stamp, Token()));
        Assert.False(await _builder.CheckAsync(original, copy, null, outcome.Stamp, Token()));
        Assert.False(await Check(text.Replace("<xades:SigningTime>2", "<xades:SigningTime>3", StringComparison.Ordinal)));
        Assert.False(await Check(Cut(text, "<xades:SignatureTimeStamp>", "</xades:SignatureTimeStamp>")));
        Assert.False(await Check(text.Replace(token, Convert.ToBase64String(TimeStamps.Token("інше"u8.ToArray(), _world.Service, Now)), StringComparison.Ordinal)));

        // Something beside the insertion: an element in it, one after it, white space at the end of the file; and no insertion at all.
        Assert.False(await Check(text.Replace("<xadesv141:ArchiveTimeStamp", "<xades:CompleteCertificateRefs/><xadesv141:ArchiveTimeStamp", StringComparison.Ordinal)));
        Assert.False(await Check(text.Replace("</xadesv141:ArchiveTimeStamp>", "</xadesv141:ArchiveTimeStamp><xades:CompleteCertificateRefs/>", StringComparison.Ordinal)));
        Assert.False(await Check(text + "\n"));
        Assert.False(await Check(Encoding.UTF8.GetString(original)));

        // An answer without a time-stamp plans nothing.
        Assert.False(await _builder.CheckAsync(original, copy, Content, new TimeStampAnswer(null, null, EvidenceFailure.StampInvalid), Token()));
    }

    [Fact]
    public async Task Without_the_document_nobody_is_asked()
    {
        var file = File();
        var asked = 0;
        TimeStampAnswer Count(byte[] imprint)
        {
            asked++;
            return _world.Answer(imprint);
        }

        Assert.Equal(LongTermCopyFailure.OriginalDamaged, (await _builder.ExtendAsync(_world.Source(file, null, Count), Token())).Failure);
        Assert.Equal(LongTermCopyFailure.CheckFailed, (await _builder.ExtendAsync(_world.Source(file, "інший"u8.ToArray(), Count), Token())).Failure);
        Assert.Equal(0, asked);

        var refused = await _builder.ExtendAsync(_world.Source(file, Content, static _ => new TimeStampAnswer(null, null, EvidenceFailure.AuthorityUnavailable)), Token());
        Assert.Equal((LongTermCopyFailure.AuthorityUnavailable, null), (refused.Failure, refused.Content));
    }

    [Fact]
    public async Task A_file_that_cannot_be_extended_says_so()
    {
        var older = new XadesOptions { SigningTime = Now.AddMinutes(-1), Unsigned = "<xades:ArchiveTimeStamp/>" };

        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync(Content, Token())).Failure);
        Assert.Equal(LongTermCopyFailure.Unreadable, (await _builder.ReadAsync(XadesFixture.File(XadesFixture.Signature(_world.Signer, [("договір.txt", Content)], older)), Token())).Failure);
        Assert.Equal(LongTermCopyForm.XadesArchiveTimeStamp, _builder.Form);
        Assert.True(_builder.Handles(SignatureFormat.XAdES, null));
        Assert.False(_builder.Handles(SignatureFormat.AsicE, SignatureFormat.XAdES));
    }

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    /// <summary>
    /// The cancellation token of the test.
    /// </summary>
    /// <returns>The token.</returns>
    private static CancellationToken Token() => TestContext.Current.CancellationToken;

    /// <summary>
    /// A file with one text replaced.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="old">The text, which must be there.</param>
    /// <param name="with">What takes its place.</param>
    /// <returns>The changed file.</returns>
    private static byte[] Replaced(byte[] file, string old, string with)
    {
        var text = Encoding.UTF8.GetString(file);
        Assert.Contains(old, text, StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes(text.Replace(old, with, StringComparison.Ordinal));
    }

    /// <summary>
    /// A text without an element.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">Its start tag.</param>
    /// <param name="end">Its end tag.</param>
    /// <returns>The rest.</returns>
    private static string Cut(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0);
        return text.Remove(from, text.IndexOf(end, from, StringComparison.Ordinal) + end.Length - from);
    }

    /// <summary>
    /// A copy without the one stretch it has more than its original.
    /// </summary>
    /// <param name="original">The original.</param>
    /// <param name="copy">The copy.</param>
    /// <returns>The rest of the copy.</returns>
    private static string Without(string original, string copy)
    {
        var start = original.Zip(copy).TakeWhile(static p => p.First == p.Second).Count();
        return copy.Remove(start, copy.Length - original.Length);
    }

    /// <summary>
    /// A signature file of the document.
    /// </summary>
    /// <param name="enveloping">Whether the document is inside.</param>
    /// <param name="stamped">Whether the signature has a time-stamp.</param>
    /// <returns>The file.</returns>
    private byte[] File(bool enveloping = false, bool stamped = false) => XadesFixture.File(XadesFixture.Signature(_world.Signer, [("договір.txt", Content)], new XadesOptions
    {
        Enveloping = enveloping,
        SigningTime = Now.AddHours(-3),
        Stamp = stamped ? value => TimeStamps.Token(value, _world.Service, Now.AddHours(-2)) : null,
    }));

    /// <summary>
    /// Extends a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The new version with its stamp.</returns>
    private async Task<LongTermCopyOutcome> ExtendAsync(byte[] file)
    {
        var outcome = await _builder.ExtendAsync(_world.Source(file, Content, _world.Answer), Token());
        Assert.Null(outcome.Failure);
        return outcome;
    }
}
