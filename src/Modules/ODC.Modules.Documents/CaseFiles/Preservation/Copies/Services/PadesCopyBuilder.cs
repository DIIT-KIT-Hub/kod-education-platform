using System.Buffers;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Extends a signed PDF: validation data in its document security store, then a document time-stamp over everything
/// (<see cref="PadesUpdates"/>).
/// </summary>
/// <param name="inspection">Reads the signatures of a PDF by the server's rules.</param>
/// <param name="inspector">Verifies a signed file.</param>
/// <param name="trust">The trust list, which holds the certificates of the time-stamping services.</param>
/// <param name="time">The clock.</param>
internal sealed class PadesCopyBuilder(PdfInspection inspection, ISignatureInspector inspector, ICertificateTrust trust, TimeProvider time) : ILongTermCopyBuilder
{
    /// <summary>
    /// The room for a token, in bytes: one takes a few kilobytes with its certificates.
    /// </summary>
    internal const int TokenSize = 16 * 1024;

    /// <summary>
    /// The revisions a new version adds.
    /// </summary>
    private const int RevisionsAdded = 2;

    /// <inheritdoc />
    public LongTermCopyForm Form => LongTermCopyForm.PadesDocumentTimeStamp;

    /// <inheritdoc />
    public bool Handles(SignatureFormat format, SignatureFormat? inside) => format == SignatureFormat.PAdES;

    /// <inheritdoc />
    public async Task<LongTermCopyReading> ReadAsync(byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var marks = await InspectAsync(content, cancellationToken);
        if (marks.Verdict != PdfCheck.Accepted || marks.Marks.All(static m => m.IsTimeStamp) || marks.Marks.Any(static m => m.ChangedLater))
        {
            return LongTermCopyReading.Refused(IsEncrypted(content) ? LongTermCopyFailure.Encrypted : LongTermCopyFailure.Unreadable);
        }

        var stamps = marks.Marks.Count(static m => m.IsTimeStamp);
        if (stamps >= PdfLimits.Default.MaxDocumentTimeStamps || RevisionsAfter(content, marks.Marks[0].Range.End) + RevisionsAdded > PdfLimits.Default.MaxRevisions)
        {
            return LongTermCopyReading.Refused(LongTermCopyFailure.LimitReached);
        }

        var subjects = new List<LongTermCopySubject>();
        var listed = trust.AllListed();
        foreach (var mark in marks.Marks)
        {
            if (ContentsOf(content, mark.Range) is not { } value || !AddSubjects(subjects, value, mark.IsTimeStamp, marks.Revocation, listed))
            {
                return LongTermCopyReading.Refused(LongTermCopyFailure.Unreadable);
            }
        }

        return new LongTermCopyReading(subjects, stamps, null);
    }

    /// <inheritdoc />
    public async Task<LongTermCopyOutcome> ExtendAsync(LongTermCopySource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            var whole = PadesUpdates.AddValidationData(source.Content, source.Evidence);
            var room = TokenSize;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var (content, range) = PadesUpdates.AddTimeStamp(whole, room);
                var answer = await source.StampAsync(ImprintOf(content, range, source.Digest), cancellationToken);
                if (answer is not { Token: { } token, Stamp: not null })
                {
                    return LongTermCopyOutcome.Refused(LongTermCopyFailures.Of(answer.Failure));
                }

                if (token.Length <= room)
                {
                    Convert.TryToHexStringLower(token, content.AsSpan(range.FirstLength + 1, token.Length * 2), out _);
                    return new LongTermCopyOutcome(content, answer, null);
                }

                // More room moves the bytes the token covers, so the larger file needs a token of its own.
                room = token.Length * 2;
            }

            return LongTermCopyOutcome.Refused(LongTermCopyFailure.StampInvalid);
        }
        catch (PdfStructureException)
        {
            return LongTermCopyOutcome.Refused(LongTermCopyFailure.Unreadable);
        }
    }

    /// <inheritdoc />
    public async Task<bool> CheckAsync(byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(stamp);
        if (content.Length <= previous.Length || !content.AsSpan(0, previous.Length).SequenceEqual(previous))
        {
            return false;
        }

        var before = await InspectAsync(previous, cancellationToken);
        var after = await InspectAsync(content, cancellationToken);
        if (before.Verdict != PdfCheck.Accepted || after.Verdict != PdfCheck.Accepted || after.Marks.Count != before.Marks.Count + 1
            || !before.Marks.SequenceEqual(after.Marks.Take(before.Marks.Count))
            || after.Marks[^1] is not { IsTimeStamp: true, ChangedLater: false } added || added.Range.End != content.Length)
        {
            return false;
        }

        // The token in the file is the one the authority gave, and it stamps what the file covers.
        if (stamp is not { Token: { } token, Stamp: { } expected } || ContentsOf(content, added.Range) is not { } written || !written.AsSpan().SequenceEqual(token)
            || TimeStampTokens.Verify(token, Covered(content, added.Range)) is not { } found || found.At != expected.At)
        {
            return false;
        }

        return await KeepsSignaturesAsync(previous, content, cancellationToken);
    }

    /// <summary>
    /// Adds the certificates one signature or time-stamp needs verified later. A time-stamp need not carry the certificate of its
    /// service, which the trust list then holds (review R3-E01).
    /// </summary>
    /// <param name="subjects">Takes them.</param>
    /// <param name="value">The CMS value.</param>
    /// <param name="isTimeStamp">Whether it is a document time-stamp.</param>
    /// <param name="revocation">The revocation data of the document security store.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <returns>Whether the value could be read.</returns>
    private static bool AddSubjects(List<LongTermCopySubject> subjects, byte[] value, bool isTimeStamp, IReadOnlyList<byte[]> revocation, X509Certificate2Collection listed)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(value);
            if (cms.SignerInfos.Count != 1)
            {
                return false;
            }

            var signer = cms.SignerInfos[0];
            if ((isTimeStamp ? TimeStampTokens.AuthorityOf(value, listed, []) : signer.Certificate) is not { } certificate)
            {
                return false;
            }

            var own = ValidationData.Of(signer);
            var data = own with { Revocation = [.. own.Revocation, .. revocation] };
            var at = isTimeStamp ? TimeStampTokens.TimeOf(value) : null;
            foreach (var token in isTimeStamp ? [] : StampsOf(signer))
            {
                if (TimeStampTokens.TimeOf(token) is not { } stampedAt)
                {
                    return false;
                }

                at = at is { } earlier && earlier < stampedAt ? earlier : stampedAt;
                if (!AddSubjects(subjects, token, isTimeStamp: true, data.Revocation, listed))
                {
                    return false;
                }
            }

            // Without a time-stamp the certificate is judged as of the moment before its end: when it was used is not proven.
            var used = at ?? new DateTimeOffset(certificate.NotAfter).AddSeconds(-1);
            subjects.Add(new LongTermCopySubject(certificate, cms.Certificates, used.ToUniversalTime(), data.Covers(certificate), isTimeStamp));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// The signature time-stamps of a signer.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The tokens.</returns>
    private static List<byte[]> StampsOf(SignerInfo signer)
        => [.. signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Where(static a => a.Oid.Value == Oids.SignatureTimeStamp).SelectMany(static a => a.Values.Cast<AsnEncodedData>()).Select(static v => v.RawData)];

    /// <summary>
    /// How many revisions follow a point of the file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="from">The point.</param>
    /// <returns>The number.</returns>
    private static int RevisionsAfter(byte[] pdf, int from) => pdf.AsSpan(from).Count("startxref"u8);

    /// <summary>
    /// Whether a PDF that cannot be extended is an encrypted one.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsEncrypted(byte[] pdf)
    {
        try
        {
            return PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default)).Trailer["Encrypt"] is not null;
        }
        catch (PdfStructureException)
        {
            return false;
        }
    }

    /// <summary>
    /// The value a byte range leaves out, without the padding.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range.</param>
    /// <returns>The value, or <see langword="null"/> when it cannot be read.</returns>
    private static byte[]? ContentsOf(byte[] pdf, PdfByteRange range)
    {
        var hex = pdf.AsSpan(range.FirstLength + 1, range.SecondOffset - range.FirstLength - 2);
        var contents = new byte[hex.Length / 2];
        if (Convert.FromHexString(hex, contents, out _, out var written) != OperationStatus.Done
            || !AsnDecoder.TryReadEncodedValue(contents.AsSpan(0, written), AsnEncodingRules.BER, out _, out _, out _, out var consumed))
        {
            return null;
        }

        return contents[..consumed];
    }

    /// <summary>
    /// The bytes a byte range covers.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Covered(byte[] pdf, PdfByteRange range) => [.. pdf.AsSpan(0, range.FirstLength), .. pdf.AsSpan(range.SecondOffset, range.SecondLength)];

    /// <summary>
    /// The digest of the bytes a byte range covers.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range.</param>
    /// <param name="digest">The digest.</param>
    /// <returns>The value.</returns>
    private static byte[] ImprintOf(byte[] pdf, PdfByteRange range, EvidenceDigest digest)
    {
        using var hash = IncrementalHash.CreateHash(EvidenceDigests.NameOf(digest));
        hash.AppendData(pdf.AsSpan(0, range.FirstLength));
        hash.AppendData(pdf.AsSpan(range.SecondOffset, range.SecondLength));
        return hash.GetHashAndReset();
    }

    /// <summary>
    /// Reads the signatures of a PDF.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures.</returns>
    /// <exception cref="TimeoutException">The server is busy with other files.</exception>
    private async Task<PdfMarks> InspectAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        var marks = await inspection.InspectAsync(pdf, cancellationToken);
        return marks.Verdict == PdfCheck.Busy ? throw new TimeoutException("The checks of PDF files are busy.") : marks;
    }

    /// <summary>
    /// Whether the verifier finds the same signers in both versions, each no worse than before.
    /// </summary>
    /// <param name="previous">The version before.</param>
    /// <param name="content">The new version.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    private async Task<bool> KeepsSignaturesAsync(byte[] previous, byte[] content, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var was = await inspector.InspectAsync(new SignedContainer("document.pdf", previous, null, now), cancellationToken);
        var found = await inspector.InspectAsync(new SignedContainer("document.pdf", content, null, now), cancellationToken);
        return was.IsSuccess && found.IsSuccess && found.Value.Signatures.Count == was.Value.Signatures.Count
            && was.Value.Signatures.Zip(found.Value.Signatures).All(static pair =>
                pair.First.Certificate == pair.Second.Certificate && pair.First.IsSeal == pair.Second.IsSeal && pair.Second.Verdict <= pair.First.Verdict);
    }
}
