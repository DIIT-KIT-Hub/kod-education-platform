using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The inspection of files signed outside the cabinet (<see cref="ISignatureInspector"/>): the same readers, limits, trust
/// and library, but every signature of a finished file, each judged at its own proven time and issued to anyone. What the
/// server cannot settle is told as such, never guessed.
/// </content>
internal sealed partial class DocumentSignatureVerifier
{
    /// <summary>
    /// The error code of a detached signature without the file it signs.
    /// </summary>
    public const string OriginalMissingCode = "import_original_missing";

    /// <summary>
    /// The error code of a file without signatures.
    /// </summary>
    public const string NoSignaturesCode = "import_no_signatures";

    /// <summary>
    /// The error code of a file with more signatures than <see cref="MaxInspectedSignatures"/>.
    /// </summary>
    public const string TooManySignaturesCode = "import_too_many_signatures";

    /// <summary>
    /// The most signatures of one file.
    /// </summary>
    public const int MaxInspectedSignatures = DocumentImport.MaxSignatures;

    /// <summary>
    /// The entry of an ASiC container that names its media type.
    /// </summary>
    private const string AsicMediaType = "mimetype";

    /// <summary>
    /// The media type of ASiC-E.
    /// </summary>
    private const string AsicExtended = "application/vnd.etsi.asic-e+zip";

    /// <inheritdoc />
    public async Task<Result<InspectedContainer>> InspectAsync(SignedContainer container, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(container);
        var bytes = container.Content;
        if (bytes.AsSpan().StartsWith("%PDF-"u8))
        {
            return await InspectPdfAsync(container, cancellationToken);
        }

        if (bytes.AsSpan().StartsWith("PK"u8))
        {
            return await InspectXmlAsync(container, budget => ReadAsic(container, budget), cancellationToken);
        }

        return IsXml(bytes)
            ? await InspectXmlAsync(container, budget => ReadXmlFile(container, budget), cancellationToken)
            : await InspectCmsAsync(container, cancellationToken);
    }

    /// <summary>
    /// Whether a file begins like XML: an angle bracket after white space and a byte order mark.
    /// </summary>
    /// <param name="bytes">The file.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsXml(ReadOnlySpan<byte> bytes)
    {
        var text = bytes.StartsWith("\uFEFF"u8) ? bytes[3..] : bytes;
        return text.TrimStart(" \t\r\n"u8).StartsWith("<"u8);
    }

    /// <summary>
    /// Reads a CMS file: the content it holds, or the original handed over beside it.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <returns>What it holds.</returns>
    private static Result<Contents> ReadCms(SignedContainer container)
    {
        if (Decode(container.Content) is not { } cms)
        {
            return Unreadable();
        }

        if (CountRefusal(cms.SignerInfos.Count) is { } refusal)
        {
            return refusal;
        }

        var held = cms.ContentInfo.Content;
        if (held.Length == 0 && container.Original is null)
        {
            return Refused(OriginalMissingCode, Texts.T("Це окремий підпис: у ньому немає самого документа. Додайте файл, який ним підписано."));
        }

        if (held.Length > 0 && container.Original is { } other && !held.AsSpan().SequenceEqual(other.Content))
        {
            return OtherDocument();
        }

        var file = container.Original ?? new InspectedFile(WithoutSignatureExtension(container.FileName), held);
        var readings = new List<Reading>();
        for (var i = 0; i < cms.SignerInfos.Count; i++)
        {
            var found = FromCms(container.Content, i, file.Content, dataChecked: true);
            if (!found.IsSuccess)
            {
                return found.Error;
            }

            readings.Add(new Reading(found.Value, null));
        }

        return new Contents(SignatureFormat.CAdES, [file], readings);
    }

    /// <summary>
    /// The name of the content of a signature file: without <c>.p7s</c> or <c>.p7m</c>.
    /// </summary>
    /// <param name="name">The name of the signature file.</param>
    /// <returns>The name.</returns>
    private static string WithoutSignatureExtension(string name)
        => Path.GetExtension(name).ToUpperInvariant() is ".P7S" or ".P7M" && Path.GetFileNameWithoutExtension(name) is { Length: > 0 } inner ? inner : name;

    /// <summary>
    /// Reads an ASiC container with every signature file of it. Every manifest must name exactly the data files, so each
    /// signature signs all of them.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>What it holds.</returns>
    /// <exception cref="XadesLimitException">Its XML goes beyond a limit.</exception>
    private static Result<Contents> ReadAsic(SignedContainer container, XadesBudget budget)
    {
        if (SafeZip.Read(container.Content) is not { } entries)
        {
            return Refused("signature_container", Texts.T("Контейнер ASiC пошкоджений або завеликий."));
        }

        var data = entries.Where(static e => !AsicEntries.IsMeta(e.Key)).ToList();
        if (!entries.Keys.Any(static name => AsicEntries.IsCadesSignature(name) || AsicEntries.IsXadesSignatures(name)))
        {
            return NoSignatures();
        }

        // The file is those entries and nothing else, as for a signature made here (review R3-D03), but the comment other programs
        // write: the container's own media type (ETSI EN 319 162-1, 4.4.3.1 and 4.4.4.1).
        var format = FormatOf(entries);
        var comment = Encoding.ASCII.GetBytes($"{AsicMediaType}={AsicEntries.ContainerTypeOf(format)}");
        if (!SafeZip.HoldsNothingElse(container.Content, comment) || !AsicEntries.AreSound(entries, format) || data.Count == 0 || (format == SignatureFormat.AsicS && data.Count != 1))
        {
            return ForeignContainer();
        }

        List<byte[]>? carried = [];
        var cades = new Dictionary<string, SignedCms>(StringComparer.Ordinal);
        foreach (var (name, bytes) in entries.Where(static e => AsicEntries.IsCadesSignature(e.Key)))
        {
            if (Decode(bytes) is not { } cms)
            {
                return Unreadable();
            }

            cades.Add(name, cms);
            carried = With(carried, CarriedCertificates.OfCms(bytes));
        }

        var xades = new List<(byte[] Bytes, XadesDocument Document)>();
        foreach (var (_, bytes) in entries.Where(static e => AsicEntries.IsXadesSignatures(e.Key)))
        {
            if (XadesDocument.Load(bytes, budget) is not { Xml.DocumentElement: { } root } file)
            {
                return Unreadable();
            }

            xades.Add((bytes, file));
            carried = With(carried, XadesSignature.CertificatesWithin(root, budget));
        }

        if (CountRefusal(cades.Values.Sum(static c => c.SignerInfos.Count) + xades.Sum(static x => x.Document.Signatures.Count)) is { } refusal)
        {
            return refusal;
        }

        var (fault, manifests) = AsicMetadata.Check(entries, cades, xades.ConvertAll(static x => x.Document), added: null, format == SignatureFormat.AsicE, budget);
        if (fault != AsicFault.None)
        {
            return fault == AsicFault.Unreadable ? Unreadable() : ForeignContainer();
        }

        var readings = new List<Reading>();
        foreach (var (name, cms) in cades)
        {
            for (var i = 0; i < cms.SignerInfos.Count; i++)
            {
                budget.Step();
                var found = format == SignatureFormat.AsicS
                    ? FromCms(entries[name], i, data[0].Value, dataChecked: true)
                    : FromManifest(entries[name], i, manifests.First(m => m.Signature == name), data);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                readings.Add(new Reading(found.Value with { ContainerCarried = carried }, null));
            }
        }

        var files = data.ConvertAll(static d => new InspectedFile(d.Key, d.Value));
        foreach (var (bytes, document) in xades)
        {
            if (AddXades(readings, bytes, document, files, carried) is { } unread)
            {
                return unread;
            }
        }

        return new Contents(format, files, readings);
    }

    /// <summary>
    /// Tells ASiC-E from ASiC-S: by the media type the container names, else by its manifests.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The format.</returns>
    private static SignatureFormat FormatOf(Dictionary<string, byte[]> entries)
    {
        var isExtended = entries.TryGetValue(AsicMediaType, out var type)
            ? Encoding.UTF8.GetString(type) == AsicExtended
            : entries.Keys.Any(static name => AsicEntries.IsManifest(name) || name == AsicEntries.PackageManifest);
        return isExtended ? SignatureFormat.AsicE : SignatureFormat.AsicS;
    }

    /// <summary>
    /// Reads a XAdES file beside the file it signs.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>What it holds.</returns>
    /// <exception cref="XadesLimitException">Its XML goes beyond a limit.</exception>
    private static Result<Contents> ReadXmlFile(SignedContainer container, XadesBudget budget)
    {
        if (XadesDocument.Load(container.Content, budget) is not { } document)
        {
            return Unreadable();
        }

        if (CountRefusal(document.Signatures.Count) is { } refusal)
        {
            return refusal;
        }

        if (container.Original is not { } original)
        {
            return Refused(OriginalMissingCode, Texts.T("Разом із підписом XAdES додайте файл, який ним підписано."));
        }

        var readings = new List<Reading>();
        return AddXades(readings, container.Content, document, [original], []) is { } unread ? unread : new Contents(SignatureFormat.XAdES, [original], readings);
    }

    /// <summary>
    /// Reads every XML signature of a file.
    /// </summary>
    /// <param name="readings">The signatures read so far.</param>
    /// <param name="bytes">The XML file.</param>
    /// <param name="document">The same, loaded.</param>
    /// <param name="files">The files it signs.</param>
    /// <param name="carried">Every certificate the whole container carries.</param>
    /// <returns>Why one cannot be read, or <see langword="null"/>.</returns>
    /// <exception cref="XadesLimitException">Its XML goes beyond a limit.</exception>
    private static Error? AddXades(List<Reading> readings, byte[] bytes, XadesDocument document, List<InspectedFile> files, IReadOnlyList<byte[]>? carried)
    {
        List<(string? Name, byte[] Data)> named = files.ConvertAll(static f => ((string?)f.Name, f.Content));
        for (var i = 0; i < document.Signatures.Count; i++)
        {
            // Everything in the file counts as carried by each of its signatures: the library reads the file whole.
            var read = ReadXades(bytes, document, document.Signatures[i], i, document.Xml.DocumentElement!, named);
            if (!read.IsSuccess)
            {
                return read.Error;
            }

            readings.Add(read.Value with { Xml = read.Value.Xml! with { ContainerCarried = carried } });
        }

        return null;
    }

    /// <summary>
    /// Refuses a file without signatures or with too many.
    /// </summary>
    /// <param name="count">How many it has.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? CountRefusal(int count) => count switch
    {
        0 => NoSignatures(),
        > MaxInspectedSignatures => Refused(TooManySignaturesCode, Texts.T("У файлі понад {0} підписів. Такий файл імпортувати не можна.", MaxInspectedSignatures)),
        _ => null,
    };

    /// <summary>
    /// The refusal of a file nobody signed.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NoSignatures() => Refused(NoSignaturesCode, Texts.T("У файлі немає підписів. Незасвідчений файл додайте як новий документ."));

    /// <summary>
    /// The certificate as the cabinet keeps it for a signature of an outsider: the taxpayer number only by its last digits.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>What is kept of it.</returns>
    private static SignerCertificate Mask(X509Certificate2 certificate)
    {
        var described = Describe(certificate);
        return described with
        {
            SubjectFullName = Cut(described.SubjectFullName, 256) ?? string.Empty,
            SubjectOrganization = Cut(described.SubjectOrganization, 256),
            SubjectTaxId = TaxNumberOf(certificate) is { } number ? $"******{number[^4..]}" : null,
            IssuerName = Cut(described.IssuerName, 256) ?? string.Empty,
            SerialNumber = Cut(described.SerialNumber, 128) ?? string.Empty,
        };
    }

    /// <summary>
    /// A text of an outsider's certificate as it is kept: without control characters and not longer than its column.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="longest">The most characters.</param>
    /// <returns>The text as it is kept.</returns>
    private static string? Cut(string? text, int longest)
    {
        if (text is null)
        {
            return null;
        }

        var clean = string.Concat(text.Where(static c => !char.IsControl(c)));
        return clean.Length <= longest ? clean : clean[..longest];
    }

    /// <summary>
    /// What a certificate is not fit for, for a signature nobody ties to an account: a seal is as good as a signature.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The reason.</returns>
    private static ImportReason FitnessOf(X509Certificate2 certificate)
    {
        var usage = certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
        if (usage is null || (usage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == X509KeyUsageFlags.None
            || ListedCertificates.MayIssue(certificate)
            || (QualifiedStatements.IsForAnother(certificate) && !QualifiedStatements.IsSeal(certificate)))
        {
            return ImportReason.NotForSigning;
        }

        return QualifiedStatements.IsQualified(certificate) ? ImportReason.None : ImportReason.NotQualified;
    }

    /// <summary>
    /// The most telling of the reasons a signature is not simply valid.
    /// </summary>
    /// <param name="reasons">The reasons, the most telling first.</param>
    /// <returns>The first that says something.</returns>
    private static ImportReason FirstOf(params ReadOnlySpan<ImportReason> reasons)
    {
        foreach (var reason in reasons)
        {
            if (reason != ImportReason.None)
            {
                return reason;
            }
        }

        return ImportReason.None;
    }

    /// <summary>
    /// A signature with its verdict.
    /// </summary>
    /// <param name="found">The signature.</param>
    /// <param name="verdict">The verdict.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="proven">The time a verified time-stamp proves, if any.</param>
    /// <param name="level">The level found, if it was read.</param>
    /// <returns>The findings about it.</returns>
    private static ImportedSignatureFindings Judged(Found found, ImportVerdict verdict, ImportReason reason, DateTimeOffset? proven = null, string? level = null)
    {
        var claimed = found.SigningTime is null ? ImportTimeSource.None : ImportTimeSource.SignatureAttribute;
        return new ImportedSignatureFindings(
            Mask(found.Certificate),
            QualifiedStatements.IsSeal(found.Certificate),
            level,
            proven ?? found.SigningTime,
            proven is null ? claimed : ImportTimeSource.TimeStamp,
            verdict,
            reason)
        {
            ValueSha256 = ValueDigestOf(found),
        };
    }

    /// <summary>
    /// The digest of a signature's value, by which another tool names the same signature.
    /// </summary>
    /// <param name="found">The signature.</param>
    /// <returns>The SHA-256, or <see langword="null"/> when the value was not read.</returns>
    private static string? ValueDigestOf(Found found)
    {
        var value = found.Xml?.Signature.Value ?? found.Value;
        return value.IsEmpty ? null : Convert.ToHexStringLower(SHA256.HashData(value.Span));
    }

    /// <summary>
    /// Whether an answer of the checks says nothing of the signature itself: the server is busy or cannot check now. The file
    /// is refused for now then, never kept with a verdict of that moment.
    /// </summary>
    /// <param name="error">The answer.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsForNow(Error error) => error.Type == ErrorType.Unavailable;

    /// <summary>
    /// What the shared checks need to know of a file: its format and its bytes. Nothing there bounds the time or names a
    /// signer, for the inspection asks for neither.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="format">Its format.</param>
    /// <returns>The evidence.</returns>
    private static SignatureEvidence EvidenceOf(SignedContainer container, SignatureFormat format)
        => new(format, container.Content, container.Content, null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, container.Now, string.Empty, NationalSignaturePriority.Low);

    /// <summary>
    /// Inspects a CMS file.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds.</returns>
    private async Task<Result<InspectedContainer>> InspectCmsAsync(SignedContainer container, CancellationToken cancellationToken)
    {
        var read = ReadCms(container);
        return read.IsSuccess ? await JudgeAllAsync(container, read.Value, cancellationToken) : read.Error;
    }

    /// <summary>
    /// Inspects a file with XML within the budget of such checks.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="read">Reads it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds.</returns>
    private async Task<Result<InspectedContainer>> InspectXmlAsync(SignedContainer container, Func<XadesBudget, Result<Contents>> read, CancellationToken cancellationToken)
    {
        var budget = xadesInspection.Budget(container.Original?.Content.Length ?? container.Content.Length);
        var (check, contents) = await xadesInspection.RunAsync(budget, () => read(budget), cancellationToken);
        if (check != XadesCheck.Done || contents is null)
        {
            return XmlRefusal(check);
        }

        return contents.IsSuccess ? await JudgeAllAsync(container, contents.Value, cancellationToken) : contents.Error;
    }

    /// <summary>
    /// Inspects a signed PDF: every signature of it, and the document time-stamps that prove when those before them existed.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds.</returns>
    private async Task<Result<InspectedContainer>> InspectPdfAsync(SignedContainer container, CancellationToken cancellationToken)
    {
        var pdf = container.Content;
        var (verdict, part, marks, revocation) = await pdfInspection.InspectAsync(pdf, cancellationToken);
        if (PdfRefusal(verdict, part) is { } refusal)
        {
            return refusal;
        }

        if (CountRefusal(marks.Count(static m => !m.IsTimeStamp)) is { } count)
        {
            return count;
        }

        var stamps = new List<(int End, DateTimeOffset At)>();
        foreach (var stamp in marks.Where(static m => m.IsTimeStamp))
        {
            if (await CheckDocumentTimeStampAsync(pdf, stamp.Range, NationalSignaturePriority.Low, cancellationToken) is not { } problem)
            {
                if (ContentsOf(pdf, stamp.Range) is { } token && TimeStampTokens.TimeOf(token) is { } at)
                {
                    stamps.Add((stamp.Range.End, at));
                }
            }
            else if (IsForNow(problem) || problem.Code == "signature_timestamp")
            {
                // A stamp of an authority nobody recognises proves nothing; a broken one means a damaged file.
                return problem;
            }
        }

        var signatures = new List<ImportedSignatureFindings>();
        foreach (var mark in marks.Where(static m => !m.IsTimeStamp))
        {
            if (!mark.IsDetachedCms || ContentsOf(pdf, mark.Range) is not { } contents || Decode(contents) is not { SignerInfos.Count: 1 })
            {
                return Unreadable();
            }

            var found = FromCms(contents, 0, Covered(pdf, mark.Range), dataChecked: true);
            if (!found.IsSuccess)
            {
                return found.Error;
            }

            var after = stamps.Where(s => s.End > mark.Range.End).Select(static s => (DateTimeOffset?)s.At).Min();
            var signature = found.Value with { Validation = found.Value.Validation with { Revocation = revocation }, DocumentStamped = after is not null };
            var judged = await JudgeAsync(signature, EvidenceOf(container, SignatureFormat.PAdES), after, mark.ChangedLater, cancellationToken);
            if (!judged.IsSuccess)
            {
                return judged.Error;
            }

            signatures.Add(judged.Value);
        }

        return new InspectedContainer(SignatureFormat.PAdES, [new InspectedFile(container.FileName, pdf)], signatures);
    }

    /// <summary>
    /// Judges every signature of a CMS file, an XML file or an ASiC container.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="contents">What it holds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files and the signatures.</returns>
    private async Task<Result<InspectedContainer>> JudgeAllAsync(SignedContainer container, Contents contents, CancellationToken cancellationToken)
    {
        // One container for all its signatures: who signed it is read from the library once (review R3-E02).
        var evidence = EvidenceOf(container, contents.Format) with { Container = new NationalContainer(container.Content) };
        var signatures = new List<ImportedSignatureFindings>();
        foreach (var reading in contents.Readings)
        {
            var judged = await JudgeReadingAsync(reading, evidence, cancellationToken);
            if (!judged.IsSuccess)
            {
                return judged.Error;
            }

            signatures.Add(judged.Value);
        }

        return new InspectedContainer(contents.Format, contents.Files, signatures);
    }

    /// <summary>
    /// Judges a signature as it was read: an XML one first gets its certificate, from the library when it is national.
    /// </summary>
    /// <param name="reading">The signature.</param>
    /// <param name="evidence">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature with its verdict, or why the file cannot be taken.</returns>
    private async Task<Result<ImportedSignatureFindings>> JudgeReadingAsync(Reading reading, SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        if (reading.Cms is { } cms)
        {
            return await JudgeAsync(cms, evidence, null, changedLater: false, cancellationToken);
        }

        if (reading.Xml is not { } xml)
        {
            return Unreadable();
        }

        if (xml.Binding is null && xml.Signature.Signer is { } signer)
        {
            return Judged(new Found(signer, xml.Signature.Carried, xml.Signature.SigningTime, null), ImportVerdict.Invalid, ImportReason.DoesNotMatch);
        }

        // The library reads the whole file to tell who signed: nothing may lead it to an authority the list does not name.
        if (xml.Signature.IsNational && (CheckCarried(xml.Carried) ?? CheckCarried(xml.ContainerCarried)) is { } foreign)
        {
            return foreign;
        }

        var found = await FromXadesAsync(xml, national, NationalSignaturePriority.Low, cancellationToken);
        return found.IsSuccess ? await JudgeAsync(found.Value, evidence, null, changedLater: false, cancellationToken) : found.Error;
    }

    /// <summary>
    /// Judges one signature: its value first, then its certificate at the time a verified time-stamp proves, or now when
    /// nothing proves a time. A revoked certificate and one whose status nobody tells settle nothing even with a proven time:
    /// the server asks for today's status only, and the answers a signature carries about itself are not authenticated here.
    /// </summary>
    /// <param name="found">The signature.</param>
    /// <param name="evidence">The file.</param>
    /// <param name="documentStamp">The earliest verified document time-stamp after it, if any.</param>
    /// <param name="changedLater">Whether what the file shows was changed after it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature with its verdict, or why the file cannot be taken.</returns>
    private async Task<Result<ImportedSignatureFindings>> JudgeAsync(Found found, SignatureEvidence evidence, DateTimeOffset? documentStamp, bool changedLater, CancellationToken cancellationToken)
    {
        var certificate = found.Certificate;
        var usesNational = UsesNational(found);
        var foreign = CheckCarried(found.Carried) ?? (usesNational ? CheckCarried(found.ContainerCarried) : null);
        if (foreign is { Code: "signature_unreadable" })
        {
            return foreign;
        }

        // The library never gets an authority the list does not name (audit SIG-04); a national digest of the files that nobody
        // compares, and a weak key, leave the value unconfirmed too.
        if ((foreign is not null && usesNational) || !SignatureAlgorithms.IsKey(certificate) || (found.Signature is { DataChecked: false } && !IsNational(certificate)))
        {
            return Judged(found, ImportVerdict.Indeterminate, ImportReason.NotConfirmed);
        }

        var stamping = await StampedAsync(found, NationalSignaturePriority.Low, cancellationToken);
        if (stamping.Problem is { } problem && IsForNow(problem))
        {
            return problem;
        }

        var proven = stamping.At ?? documentStamp;
        var validFrom = new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero);
        var validTo = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero);
        var judgedAt = proven ?? evidence.Now;
        var isInForce = judgedAt >= validFrom && judgedAt <= validTo;

        // The chain of a certificate that was not in force is still asked for, at a moment it was: the issuer tells more.
        var at = judgedAt < validFrom ? validFrom : judgedAt;

        // A second before the end: OpenSSL counts the last second as past, and the issuer would be unknown (review R7-F01).
        at = at >= validTo ? validTo.AddSeconds(-1) : at;
        var status = ImportReason.None;
        if (await CheckValueAsync(found, evidence, at, cancellationToken) is { } refusal)
        {
            switch (refusal.Code)
            {
                case "signature_document_mismatch" or "signature_invalid":
                    return Judged(found, ImportVerdict.Invalid, ImportReason.DoesNotMatch, proven);
                case "signature_algorithm":
                    return Judged(found, ImportVerdict.Indeterminate, ImportReason.NotConfirmed, proven);
                case "certificate_untrusted" when usesNational:
                    // The library answers so before or instead of comparing the value: nothing is confirmed.
                    return Judged(found, ImportVerdict.Indeterminate, ImportReason.NotConfirmed, proven);
                case "certificate_untrusted":
                    status = ImportReason.UnknownIssuer;
                    break;
                case "certificate_revoked":
                    status = ImportReason.Revoked;
                    break;
                case "certificate_status_unknown":
                    status = ImportReason.StatusUnknown;
                    break;
                default:
                    return refusal;
            }
        }

        var (archived, archiveProblem) = await CheckArchiveAsync(found, evidence, cancellationToken);
        if (archiveProblem is { Code: not ("signature_timestamp_untrusted" or "certificate_status_unknown") } damaged)
        {
            // As of a document time-stamp: one of a service nobody recognises proves nothing, a broken one means a damaged file.
            return damaged;
        }

        var (plain, _, levelProblem) = await LevelOfAsync(found, evidence, stamping.At is not null, cancellationToken);
        if (levelProblem is not null)
        {
            return levelProblem;
        }

        var level = SignatureLevels.CadesArchived(plain, found.Validation, archived, certificate);
        var reason = FirstOf(
            foreign is null ? ImportReason.None : ImportReason.UnknownIssuer,
            status == ImportReason.StatusUnknown ? ImportReason.None : status,
            isInForce ? ImportReason.None : ImportReason.NotInForce,
            status,
            FitnessOf(certificate),
            changedLater ? ImportReason.ChangedLater : ImportReason.None);
        if (reason != ImportReason.None)
        {
            return Judged(found, ImportVerdict.Indeterminate, reason, proven, level);
        }

        return Judged(found, proven is null ? ImportVerdict.ValidNoTimeProof : ImportVerdict.Valid, ImportReason.None, proven, level);
    }

    /// <summary>
    /// What was read of a file: the files it signs and its signatures.
    /// </summary>
    /// <param name="Format">The format.</param>
    /// <param name="Files">The files it signs.</param>
    /// <param name="Readings">The signatures.</param>
    private sealed record Contents(SignatureFormat Format, List<InspectedFile> Files, List<Reading> Readings);
}
