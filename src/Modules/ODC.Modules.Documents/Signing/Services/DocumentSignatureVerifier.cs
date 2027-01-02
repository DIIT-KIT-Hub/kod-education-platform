using System.Formats.Asn1;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies the signature files of documents on the server. It finds the new signature and the bytes it signs — the
/// document (CAdES, ASiC-S), the signed byte ranges of the PDF (PAdES), the manifest of the container (ASiC-E with
/// CAdES) or the files an XML signature references (XAdES, alone or in an ASiC container: <see cref="XadesSignature"/>)
/// — and checks that the file belongs to the document: the PDF starts with the document or the previous version, the
/// container holds the document unchanged, a cumulative file keeps every earlier signature. A signature with SHA-2 and
/// an ECDSA or RSA key is verified here in full (the value, the certificate's usage and qualification, the chain to a
/// CA of the trust list at the signing time, revocation); one of the national algorithms by the provider's library on
/// the server (<see cref="INationalSignatures"/>). What the server cannot verify — a national algorithm while the
/// library is not installed, an ASiC-E manifest with a national digest — is always refused, in every environment.
/// The certificate always has to be a qualified signing certificate of the signer, in force at the signing time.
/// PDFs and XML are read within limits (<see cref="PdfInspection"/>, <see cref="XadesInspection"/>): beyond them a file
/// is refused as too complex, and a server busy with too many of them asks to try again.
/// </summary>
/// <param name="trust">The trust list of qualified providers.</param>
/// <param name="national">The server-side verifier of the national algorithms.</param>
/// <param name="pdfInspection">Checks the structure of signed PDFs within its limits.</param>
/// <param name="xadesInspection">Reads and verifies XML signatures within their limits.</param>
internal sealed partial class DocumentSignatureVerifier(ICertificateTrust trust, INationalSignatures national, PdfInspection pdfInspection, XadesInspection xadesInspection) : ISignatureVerifier, ISignatureInspector
{
    /// <summary>
    /// The refusal while the server is checking too many PDFs or XML signatures at once (503: try again; nothing is
    /// kept).
    /// </summary>
    public const string BusyCode = "signature_busy";

    /// <summary>
    /// The refusal of a seal of another organization than the document's (409).
    /// </summary>
    public const string OtherOrganizationCode = "seal_other_organization";

    /// <summary>
    /// The X.520 serialNumber attribute that carries «TINUA-…» / «EDRPOU…» identifiers in Ukrainian certificates.
    /// </summary>
    private const string SerialNumberOid = "2.5.4.5";

    /// <summary>
    /// The subject directory attributes extension (RFC 5280), where older Ukrainian certificates keep the ДРФО code.
    /// </summary>
    private const string SubjectDirectoryAttributesOid = "2.5.29.9";

    /// <summary>
    /// The ДРФО code (the taxpayer number, РНОКПП) among the subject directory attributes (ДСТУ 4145 profile).
    /// </summary>
    private const string DrfoOid = "1.2.804.2.1.1.1.11.1.4.1.1";

    /// <summary>
    /// The ЄДРПОУ code of the organization among the subject directory attributes (the same profile).
    /// </summary>
    private const string EdrpouOid = "1.2.804.2.1.1.1.11.1.4.2.1";

    /// <summary>
    /// The X.520 organizationIdentifier attribute (ETSI EN 319 412-1 §5.1.4).
    /// </summary>
    private const string OrganizationIdentifierOid = "2.5.4.97";

    /// <summary>
    /// What stands before the ЄДРПОУ code in that attribute: the national trade register of Ukraine.
    /// </summary>
    private const string TradeRegisterPrefix = "NTRUA-";

    /// <summary>
    /// The key algorithms of ДСТУ 4145 (the polynomial and the optimal normal basis), whose XML signatures the
    /// provider's library verifies.
    /// </summary>
    private const string Dstu4145KeyPrefix = "1.2.804.2.1.1.1.1.3.1.";

    /// <summary>
    /// The SHA-2 digests the server computes, by algorithm.
    /// </summary>
    private static readonly Dictionary<string, Func<byte[], byte[]>> Sha2 = new(StringComparer.Ordinal)
    {
        [Oids.Sha256] = SHA256.HashData,
        [Oids.Sha384] = SHA384.HashData,
        [Oids.Sha512] = SHA512.HashData,
    };

    /// <summary>
    /// The national digests (ГОСТ 34.311, ДСТУ 7564 of 256, 384 and 512 bits) left to the provider's library.
    /// </summary>
    private static readonly HashSet<string> National = new(StringComparer.Ordinal)
    {
        Oids.Gost34311, Oids.Kupyna256, Oids.Kupyna384, Oids.Kupyna512,
    };

    /// <summary>
    /// The key algorithms whose signatures .NET verifies (RSA, ECDSA).
    /// </summary>
    private static readonly HashSet<string> VerifiableKeys = new(StringComparer.Ordinal) { "1.2.840.113549.1.1.1", "1.2.840.10045.2.1" };

    /// <inheritdoc />
    public async Task<Result<VerifiedSignature>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var found = evidence.Format switch
        {
            SignatureFormat.CAdES => FromCades(evidence),
            SignatureFormat.PAdES => await FromPdfAsync(evidence, cancellationToken),
            SignatureFormat.AsicS or SignatureFormat.AsicE or SignatureFormat.XAdES => await FromXmlAsync(evidence, cancellationToken),
            _ => Unreadable(),
        };

        return found.IsSuccess ? await CheckAsync(found.Value, evidence, cancellationToken) : found.Error;
    }

    /// <summary>
    /// The bytes of a memory: its array itself when it is a whole array (an upload read once is not copied again), else
    /// a copy. The verifier never writes into them.
    /// </summary>
    /// <param name="memory">The memory.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Bytes(ReadOnlyMemory<byte> memory)
        => MemoryMarshal.TryGetArray(memory, out var segment) && segment.Array is { } array && segment.Offset == 0 && segment.Count == array.Length
            ? array
            : memory.ToArray();

    /// <summary>
    /// Reads the taxpayer number (РНОКПП) a certificate carries: the subject's serialNumber «TINUA-…» (or ten digits
    /// alone), else the ДРФО code of the subject directory attributes.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    internal static string? TaxNumberOf(X509Certificate2 certificate)
    {
        if (Attribute(certificate.SubjectName, SerialNumberOid)?.Trim() is { } serial)
        {
            var digits = serial.StartsWith("TINUA-", StringComparison.OrdinalIgnoreCase) ? serial[6..] : serial;
            if (TaxNumber.IsValid(digits))
            {
                return digits;
            }
        }

        return DirectoryAttributes(certificate, DrfoOid).Find(static drfo => TaxNumber.IsValid(drfo));
    }

    /// <summary>
    /// Reads the code of the organization (ЄДРПОУ) a certificate carries: the subject's organizationIdentifier
    /// «NTRUA-…», and the ЄДРПОУ code of the subject directory attributes.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The code; or <see langword="null"/> when it carries none or its attributes name different ones.</returns>
    internal static string? OrganizationCodeOf(X509Certificate2 certificate)
    {
        var codes = Attributes(certificate.SubjectName, OrganizationIdentifierOid)
            .Select(static v => v.Trim())
            .Where(static v => v.StartsWith(TradeRegisterPrefix, StringComparison.OrdinalIgnoreCase))
            .Select(static v => v[TradeRegisterPrefix.Length..])
            .Concat(DirectoryAttributes(certificate, EdrpouOid))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return codes is [var code] && EdrpouCode.IsValid(code) ? code : null;
    }

    /// <summary>
    /// Describes a signer certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The certificate data.</returns>
    internal static SignerCertificate Describe(X509Certificate2 certificate) => new(
        certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false),
        Attribute(certificate.SubjectName, Oids.OrganizationName),
        Attribute(certificate.SubjectName, SerialNumberOid),
        certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: true),
        certificate.SerialNumber,
        new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero),
        new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero));

    /// <summary>
    /// Rewrites a CMS SignedData as a detached one with a single signer (the chosen one) and every certificate: the
    /// form the verifiers take, whatever the container held (the document inside, earlier signers).
    /// </summary>
    /// <param name="cms">The CMS bytes.</param>
    /// <param name="index">The signer to keep.</param>
    /// <returns>The detached single-signer CMS.</returns>
    internal static byte[] Reduce(byte[] cms, int index)
    {
        var outer = new AsnReader(cms, AsnEncodingRules.BER);
        var contentInfo = outer.ReadSequence();
        var contentType = contentInfo.ReadObjectIdentifier();
        var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        var version = signedData.ReadEncodedValue();
        var digestAlgorithms = signedData.ReadEncodedValue();
        var encapsulated = signedData.ReadSequence();
        var encapsulatedType = encapsulated.ReadObjectIdentifier();
        var extras = new List<ReadOnlyMemory<byte>>();
        while (signedData.HasData && signedData.PeekTag().TagClass == TagClass.ContextSpecific)
        {
            extras.Add(signedData.ReadEncodedValue());
        }

        var signerInfos = signedData.ReadSetOf();
        var signers = new List<ReadOnlyMemory<byte>>();
        while (signerInfos.HasData)
        {
            signers.Add(signerInfos.ReadEncodedValue());
        }

        var writer = new AsnWriter(AsnEncodingRules.BER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(contentType);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            {
                using (writer.PushSequence())
                {
                    writer.WriteEncodedValue(version.Span);
                    writer.WriteEncodedValue(digestAlgorithms.Span);
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(encapsulatedType);
                    }

                    foreach (var extra in extras)
                    {
                        writer.WriteEncodedValue(extra.Span);
                    }

                    using (writer.PushSetOf())
                    {
                        writer.WriteEncodedValue(signers[index].Span);
                    }
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// The answer to the structural check of a signed PDF (<see cref="PdfInspection"/>): nothing when it was accepted,
    /// else the error the signer sees. The shared fixtures of both PDF readers name these codes
    /// (<c>tests/fixtures/pdf-parity</c>, review R6-Y01).
    /// </summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="part">The part of the file it is about.</param>
    /// <returns>The error, or <see langword="null"/> when the structure was accepted.</returns>
    internal static Error? PdfRefusal(PdfCheck verdict, PdfPart part) => verdict switch
    {
        PdfCheck.Changed when part == PdfPart.Signers => Refused("signature_signers", Texts.T("Файл має містити рівно один новий підпис.")),
        PdfCheck.Changed when part == PdfPart.ValidationData => Refused("signature_coverage", Texts.T("Підпис PDF охоплює не весь файл: підпишіть останню версію ще раз.")),
        PdfCheck.Changed => Refused("signature_pdf_changed", Texts.T("Підписаний PDF змінює вміст документа, а не лише додає підпис. Підпишіть останню версію ще раз.")),
        PdfCheck.Malformed => Refused("signature_unreadable", Texts.T("Не вдалося прочитати структуру PDF: файл пошкоджений. Збережіть документ як новий PDF і спробуйте ще раз.")),
        PdfCheck.TooComplex => Refused("signature_unreadable", Texts.T("PDF надто складний для перевірки на сервері: у ньому забагато об'єктів, рівнів вкладення або стиснених даних. Збережіть документ як новий PDF і спробуйте ще раз.")),
        PdfCheck.Busy => new Error(BusyCode, Texts.T("Сервер зараз перевіряє багато PDF. Спробуйте ще раз за хвилину."), ErrorType.Unavailable),
        _ => null,
    };

    /// <summary>
    /// Finds the new CAdES signature: the only one of a first signature, or the one more of an appended file that keeps
    /// every earlier signature whole (<see cref="Added"/>); the document is the content (inside or outside the
    /// container).
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private static Result<Found> FromCades(SignatureEvidence evidence)
    {
        var bytes = Bytes(evidence.Signed);
        if (Decode(bytes) is not { } cms)
        {
            return Unreadable();
        }

        var document = Bytes(evidence.Document);

        // A detached signature decodes with empty content (Detached tells only how the object was constructed); one that
        // must hold the bytes (the confirmation of a taxpayer number) is refused without them.
        if (cms.ContentInfo.Content.Length > 0 && !cms.ContentInfo.Content.AsSpan().SequenceEqual(document))
        {
            return OtherDocument();
        }

        if (evidence.Enveloped && (cms.ContentInfo.Content.Length == 0 || evidence.Previous is not null))
        {
            return OtherDocument();
        }

        var index = 0;
        if (evidence.Previous is { } previous)
        {
            if (Added(previous.ToArray(), bytes) is not [var added])
            {
                return NotThePrevious();
            }

            index = added;
        }
        else if (cms.SignerInfos.Count != 1)
        {
            return Refused("signature_signers", Texts.T("Файл має містити рівно один підпис."));
        }

        return FromCms(bytes, index, document, dataChecked: true);
    }

    /// <summary>
    /// Finds the new signature of an ASiC container: the container holds the document unchanged as its only data file,
    /// an appended one keeps every earlier signature and manifest; the new CAdES signature signs the document (ASiC-S) or
    /// its manifest, whose digest of the document is checked when it is SHA-2 (ASiC-E); a new XAdES signature (one
    /// inserted into a signatures file the previous version holds whole, or in a file of its own; <see cref="XadesDocument.Inserted"/>) signs the data files themselves. A container of several files (<see cref="SignatureEvidence.Files"/>, ASiC-E only) holds
    /// exactly those files, and the manifest names each of them with its digest. Beside its signatures the metadata holds nothing
    /// (<see cref="AsicMetadata"/>, review R3-C02). Its XML is read within the check's budget (<see cref="XadesInspection"/>).
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The signature found (a XAdES signature still without its signer), or the refusal.</returns>
    /// <exception cref="XadesLimitException">The XML goes beyond a limit.</exception>
    private static Result<Reading> FromAsic(SignatureEvidence evidence, XadesBudget budget)
    {
        if (SafeZip.Read(evidence.Signed) is not { } entries)
        {
            return Refused("signature_container", Texts.T("Контейнер ASiC пошкоджений або завеликий."));
        }

        // The file is those entries and nothing else (review R3-D03): no entry its directory does not list, no other name
        // before an entry's data, no comment and no folder.
        if (!SafeZip.HoldsNothingElse(evidence.Signed) || !AsicEntries.AreSound(entries, evidence.Format))
        {
            return ForeignContainer();
        }

        var data = entries.Where(static e => !AsicEntries.IsMeta(e.Key)).ToList();
        if (evidence.Files is { } files)
        {
            if (evidence.Format != SignatureFormat.AsicE || evidence.Previous is not null || !HoldsExactly(data, files))
            {
                return OtherDocument();
            }
        }
        else if (data is not [var single] || !single.Value.AsSpan().SequenceEqual(evidence.Document.Span))
        {
            return OtherDocument();
        }

        var document = data[0];

        Dictionary<string, byte[]>? before = null;
        if (evidence.Previous is { } previous)
        {
            before = SafeZip.Read(previous);
            if (before is null || before.Any(e => !AsicEntries.IsMeta(e.Key) && !(entries.TryGetValue(e.Key, out var same) && same.AsSpan().SequenceEqual(e.Value))))
            {
                return NotThePrevious();
            }

            // Nothing of the previous version may go: a signature file the next signer drops would take an earlier
            // signer with it (review H2).
            if (before.Keys.Any(name => !entries.ContainsKey(name)))
            {
                return NotThePrevious();
            }
        }

        // Every certificate any signature file of the container carries: the provider's library reads the container whole.
        List<byte[]>? carried = [];
        var cades = new Dictionary<string, SignedCms>(StringComparer.Ordinal);
        var added = new List<(string Name, byte[] Bytes, int Index)>();
        foreach (var (name, bytes) in entries.Where(static e => AsicEntries.IsCadesSignature(e.Key)))
        {
            if (Decode(bytes) is not { } cms)
            {
                return Unreadable();
            }

            cades.Add(name, cms);
            carried = With(carried, CarriedCertificates.OfCms(bytes));
            if (before?.TryGetValue(name, out var earlier) == true)
            {
                if (Added(earlier, bytes) is not { } indexes)
                {
                    return NotThePrevious();
                }

                added.AddRange(indexes.Select(i => (name, bytes, i)));
            }
            else
            {
                added.AddRange(Enumerable.Range(0, cms.SignerInfos.Count).Select(i => (name, bytes, i)));
            }
        }

        // A XAdES signatures file of the previous version stays whole (review R3-V03): as it was (the IIT library appends
        // a signatures file of its own), or with the new signature inserted among its root's children and nothing else
        // changed — not an earlier signature (its value, its unsigned properties: a time-stamp, validation data), not the
        // root, its attributes and namespace declarations, the order or the text between the signatures, which the earlier
        // ones' canonical forms depend on (XadesDocument.Inserted, within the budget) —, and the inserted signature takes
        // no identifier of the file's. A file the previous version holds as it is adds nothing, but is read like the others:
        // for what else it holds and for the certificates the provider's library would find in it (review R3-C02).
        var xades = new List<XadesDocument>();
        var xmlAdded = new List<(byte[] Bytes, XadesDocument Document, XmlElement Signature, int Index, XmlElement Scope)>();
        foreach (var (name, bytes) in entries.Where(static e => AsicEntries.IsXadesSignatures(e.Key)))
        {
            if (XadesDocument.Load(bytes, budget) is not { } signaturesFile)
            {
                return Unreadable();
            }

            xades.Add(signaturesFile);
            carried = With(carried, XadesSignature.CertificatesWithin(signaturesFile.Xml.DocumentElement!, budget));
            byte[]? was = null;
            if (before?.TryGetValue(name, out was) == true && was.AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            var signatures = signaturesFile.Signatures;
            IReadOnlyList<int> inserted = [.. Enumerable.Range(0, signatures.Count)];
            if (was is not null)
            {
                if (XadesDocument.Inserted(was, bytes, budget) is not { } grown
                    || grown.Any(i => i >= signatures.Count || !signaturesFile.OwnsIdentifiers(signatures[i])))
                {
                    return NotThePrevious();
                }

                inserted = grown;
            }

            foreach (var i in inserted)
            {
                budget.Step();

                // Of a new file everything in it is new; of one that grew only the signature is.
                xmlAdded.Add((bytes, signaturesFile, signatures[i], i, was is null ? signaturesFile.Xml.DocumentElement! : signatures[i]));
            }
        }

        // Earlier manifests and anything else of the metadata stay as they were.
        if (before is not null && before.Any(e => AsicEntries.IsMeta(e.Key) && !AsicEntries.IsXadesSignatures(e.Key) && !AsicEntries.IsCadesSignature(e.Key)
            && !(entries.TryGetValue(e.Key, out var same) && same.AsSpan().SequenceEqual(e.Value))))
        {
            return NotThePrevious();
        }

        if (added.Count + xmlAdded.Count != 1)
        {
            return Refused("signature_signers", Texts.T("Файл має містити рівно один новий підпис."));
        }

        var (fault, manifests) = AsicMetadata.Check(entries, cades, xades, added is [var newest] ? newest.Name : null, evidence.Format == SignatureFormat.AsicE, budget);
        if (fault != AsicFault.None)
        {
            return fault == AsicFault.Unreadable ? Unreadable() : ForeignContainer();
        }

        if (xmlAdded is [var (xmlBytes, xmlDocument, xmlSignature, xmlIndex, xmlScope)])
        {
            // A XAdES signature of a container references its data files by their names in it.
            var read = ReadXades(xmlBytes, xmlDocument, xmlSignature, xmlIndex, xmlScope, [.. data.Select(static d => ((string?)d.Key, d.Value))]);
            return read.IsSuccess ? read.Value with { Xml = read.Value.Xml! with { ContainerCarried = carried } } : read;
        }

        var (signatureName, signature, index) = added[0];

        if (evidence.Format == SignatureFormat.AsicS)
        {
            return Reading.Of(FromCms(signature, index, document.Value, dataChecked: true), carried);
        }

        var own = manifests.First(m => string.Equals(m.Signature, signatureName, StringComparison.Ordinal));
        if (evidence.Files is not null)
        {
            return Reading.Of(FromManifest(signature, index, own, data), carried);
        }

        if (own.References.FirstOrDefault(r => string.Equals(r.Entry, document.Key, StringComparison.Ordinal)) is not { } reference)
        {
            return OtherDocument();
        }

        var hash = AsicMetadata.DigestOf(reference.Algorithm);
        if (hash is not null && !CryptographicOperations.FixedTimeEquals(hash(document.Value), reference.Digest))
        {
            return OtherDocument();
        }

        return Reading.Of(FromCms(signature, index, own.Bytes, dataChecked: hash is not null), carried);
    }

    /// <summary>
    /// Adds the certificates of one signature file to those of the others.
    /// </summary>
    /// <param name="all">The certificates so far, or <see langword="null"/> when a file's could not be read.</param>
    /// <param name="more">The certificates of the file, or <see langword="null"/> when they cannot be read.</param>
    /// <returns>All of them, or <see langword="null"/>.</returns>
    private static List<byte[]>? With(List<byte[]>? all, IReadOnlyList<byte[]>? more) => all is null || more is null ? null : [.. all, .. more];

    /// <summary>
    /// Whether the data files of a container are exactly the signed files, compared by content (each file matches one
    /// data file of its own; nothing is left over on either side).
    /// </summary>
    /// <param name="data">The data files of the container.</param>
    /// <param name="files">The signed files.</param>
    /// <returns>Whether they are.</returns>
    private static bool HoldsExactly(List<KeyValuePair<string, byte[]>> data, IReadOnlyList<ReadOnlyMemory<byte>> files)
    {
        if (data.Count != files.Count || data.Count == 0)
        {
            return false;
        }

        var left = new List<byte[]>(data.Select(static d => d.Value));
        foreach (var file in files)
        {
            var match = left.FindIndex(d => d.AsSpan().SequenceEqual(file.Span));
            if (match < 0)
            {
                return false;
            }

            left.RemoveAt(match);
        }

        return true;
    }

    /// <summary>
    /// Reads the CAdES signature of the manifest of a container of several files: the manifest must name every data
    /// file and nothing else, and each SHA-2 digest must match its file (a national digest is left to nobody: the
    /// signature then counts as not verified by the server). A file is named by the entry the manifest's URI stands for
    /// (<see cref="AsicReference.Entry"/>, review R3-D01).
    /// </summary>
    /// <param name="signature">The CMS bytes.</param>
    /// <param name="index">The new signer.</param>
    /// <param name="manifest">The manifest (what the signature signs).</param>
    /// <param name="data">The data files of the container.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private static Result<Found> FromManifest(byte[] signature, int index, AsicManifest manifest, List<KeyValuePair<string, byte[]>> data)
    {
        if (manifest.References.Count != data.Count)
        {
            return OtherDocument();
        }

        var checkedHere = true;
        foreach (var (name, bytes) in data)
        {
            if (manifest.References.FirstOrDefault(r => string.Equals(r.Entry, name, StringComparison.Ordinal)) is not { } reference)
            {
                return OtherDocument();
            }

            if (AsicMetadata.DigestOf(reference.Algorithm) is not { } hash)
            {
                checkedHere = false;
            }
            else if (!CryptographicOperations.FixedTimeEquals(hash(bytes), reference.Digest))
            {
                return OtherDocument();
            }
        }

        return FromCms(signature, index, manifest.Bytes, dataChecked: checkedHere);
    }

    /// <summary>
    /// Reads the one XML signature of a standalone XAdES file over the signed files (one, or several by their names).
    /// XAdES signatures are independent: a file holds one signature and continues no other. The file is read within the
    /// check's budget (<see cref="XadesInspection"/>).
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The signature found (still without its signer), or the refusal.</returns>
    /// <exception cref="XadesLimitException">The XML goes beyond a limit.</exception>
    private static Result<Reading> FromXmlFile(SignatureEvidence evidence, XadesBudget budget)
    {
        var bytes = Bytes(evidence.Signed);
        if (XadesDocument.Load(bytes, budget) is not { } document)
        {
            return Unreadable();
        }

        if (document.Signatures is not [var only])
        {
            return Refused("signature_signers", Texts.T("Файл має містити рівно один підпис."));
        }

        var names = evidence.FileNames;
        List<(string? Name, byte[] Data)> files = evidence.Files is { } many
            ? [.. many.Select((file, i) => (names is not null && i < names.Count ? names[i] : null, Bytes(file)))]
            : [(names is [var name, ..] ? name : null, Bytes(evidence.Document))];
        return ReadXades(bytes, document, only, 0, only, files);
    }

    /// <summary>
    /// Reads one XML signature (XAdES) over the signed files, within the check's budget: the signature itself, whether
    /// every reference stands for one of the files and every file is signed (<see cref="XadesSignature.Bind"/>) and a
    /// signature time-stamp .NET verifies. Its signer is named afterwards, outside the budget's turn
    /// (<see cref="FromXadesAsync"/>): a signature of the national algorithms asks the provider's library — and before that,
    /// here, it passes every structural check the server's own verification makes (<see cref="XadesSignature.Cover"/>:
    /// each reference resolved within the budget, a reference of the signed properties' type to the signature's own
    /// signed properties only, transforms the server understands), so the library never processes what the budget did
    /// not measure (review R3-W05).
    /// </summary>
    /// <param name="file">The XML file that holds the signature.</param>
    /// <param name="document">The file read.</param>
    /// <param name="element">The signature.</param>
    /// <param name="index">Its index among the signatures of the file.</param>
    /// <param name="scope">What of the file is new: the signature, or the whole file.</param>
    /// <param name="files">The signed files with their names.</param>
    /// <returns>What was read, or the refusal.</returns>
    /// <exception cref="XadesLimitException">The XML goes beyond a limit.</exception>
    private static Result<Reading> ReadXades(byte[] file, XadesDocument document, XmlElement element, int index, XmlElement scope, IReadOnlyList<(string? Name, byte[] Data)> files)
    {
        if (XadesSignature.Read(document, element, index) is not { } signature)
        {
            return Unreadable();
        }

        var binding = signature.Bind(files) is { } bound && bound.SignsTheFiles(signature.Budget) ? bound : null;
        if (binding is not null && signature.IsNational && signature.Cover(binding) is null)
        {
            return Refused("signature_invalid", Texts.T("Підпис недійсний: він не відповідає документу або ключу сертифіката."));
        }

        var stamp = signature.StampHere();
        var nationalStamp = stamp is null && signature.NationalStampHere() is { } token ? new NationalStamp(token.Token, token.Covered) : null;
        var bareStamp = stamp is null && nationalStamp is null && signature.BareStampHere() is { } bare ? new BareStamp(bare.Token, bare.Covered) : null;
        return new Reading(null, new XmlRead(signature, binding, file, stamp)
        {
            NationalStamp = nationalStamp,
            BareStamp = bareStamp,
            Carried = XadesSignature.CertificatesWithin(scope, signature.Budget),
            Validation = signature.Validation(),
        });
    }

    /// <summary>
    /// The signature found of an XML signature read: its signer's certificate (the one its signed properties name; for
    /// the national algorithms the one the provider's library reads), the other certificates it carries, its signing
    /// time and its time-stamp; refused when it has no signer or signs other files.
    /// </summary>
    /// <param name="read">The signature read.</param>
    /// <param name="national">The provider's library: it names the signer of a signature of the national algorithms.</param>
    /// <param name="priority">Whose turn comes first at the library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private static async Task<Result<Found>> FromXadesAsync(XmlRead read, INationalSignatures national, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        // A signature of the national algorithms names its certificate by a digest .NET cannot compute: the library
        // reads which certificate signed (it verifies the value with that very certificate later). It is asked only about
        // a signature of the files whose references the server resolved within the budget (review R3-W05: ReadXades).
        var signature = read.Signature;
        var signer = signature.Signer;
        if (signature.IsNational)
        {
            if (read.Binding is null)
            {
                return OtherDocument();
            }

            if (await national.XmlSignerAsync(read.File, signature.Index, priority, cancellationToken) is not { } named)
            {
                return Unverified();
            }

            signer = named;
        }

        if (signer is null)
        {
            return Refused("signature_certificate", Texts.T("Підпис не містить сертифіката підписанта."));
        }

        if (read.Binding is not { } binding)
        {
            return OtherDocument();
        }

        return new Found(signer, signature.Carried, signature.SigningTime, null)
        {
            Xml = new XmlSigned(signature, binding, read.File),
            Stamp = read.Stamp,
            NationalStamp = read.NationalStamp,
            BareStamp = read.BareStamp,
            Carried = read.Carried,
            ContainerCarried = read.ContainerCarried,
            Validation = read.Validation,
        };
    }

    /// <summary>
    /// Reads one signer of a CMS signature over known bytes: its certificate, signing time, digest and the detached
    /// single-signer form the verifiers take.
    /// </summary>
    /// <param name="cms">The CMS bytes.</param>
    /// <param name="index">The signer.</param>
    /// <param name="data">The bytes it signs.</param>
    /// <param name="dataChecked">Whether those bytes are known to stand for the document.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private static Result<Found> FromCms(byte[] cms, int index, byte[] data, bool dataChecked)
    {
        var single = new SignedCms(new ContentInfo(data), detached: true);
        byte[] reduced;
        try
        {
            reduced = Reduce(cms, index);
            single.Decode(reduced);
        }
        catch (Exception exception) when (exception is AsnContentException or CryptographicException or ArgumentOutOfRangeException)
        {
            return Unreadable();
        }

        var signer = single.SignerInfos[0];
        if (signer.Certificate is not { } certificate)
        {
            return Refused("signature_certificate", Texts.T("Підпис не містить сертифіката підписанта."));
        }

        if (!CmsSignedAttributes.AreSound(signer, certificate, out var named))
        {
            return Misnamed();
        }

        var attributes = signer.SignedAttributes.Cast<CryptographicAttributeObject>().ToList();
        var digest = attributes.FirstOrDefault(static a => a.Oid.Value == CmsSignedAttributes.MessageDigestOid)?.Values.Cast<AsnEncodedData>().Select(static v => DigestOf(v)).FirstOrDefault();
        var time = attributes.FirstOrDefault(static a => a.Oid.Value == CmsSignedAttributes.SigningTimeOid)?.Values.Cast<AsnEncodedData>().Select(static v => new Pkcs9SigningTime(v.RawData).SigningTime).FirstOrDefault();
        DateTimeOffset? signingTime = time is { } moment ? new DateTimeOffset(DateTime.SpecifyKind(moment.ToUniversalTime(), DateTimeKind.Utc)) : null;
        return new Found(certificate, single.Certificates, signingTime, new SignedBytes(reduced, data, signer.DigestAlgorithm.Value ?? string.Empty, digest, dataChecked, named))
        {
            Stamp = StampOf(signer),
            NationalStamp = NationalStampOf(signer),
            BareStamp = BareStampOf(signer),
            Carried = CarriedCertificates.OfCms(reduced),
            Value = signer.GetSignature(),
            Validation = ValidationData.Of(signer),
            Archive = signer.UnsignedAttributes.Cast<CryptographicAttributeObject>().Any(static a => a.Oid.Value == CadesArchive.StampOid) ? new Archived(cms, index, data) : null,
        };
    }

    /// <summary>
    /// Reads the signature time-stamp (RFC 3161 token in the unsigned attribute <c>signature-time-stamp</c>) the server can
    /// verify itself: the token's own signature and that it covers this signer's signature value
    /// (<see cref="TimeStampTokens.Verify"/>); of several, the first one of a time-stamping authority. Whether the authority
    /// is recognised is told later (<see cref="StampedAsync"/>). A token of the national algorithms cannot be verified
    /// here: <see cref="NationalStampOf"/> keeps it for the provider's library. Nor can one that carries no certificate of
    /// its service: <see cref="BareStampOf"/> keeps it until the trust list is at hand.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The time-stamp, or <see langword="null"/>.</returns>
    private static TimeStamp? StampOf(SignerInfo signer)
    {
        TimeStamp? other = null;
        foreach (var attribute in signer.UnsignedAttributes)
        {
            if (attribute.Oid.Value != Oids.SignatureTimeStamp)
            {
                continue;
            }

            foreach (var value in attribute.Values)
            {
                if (TimeStampTokens.Verify(value.RawData, signer.GetSignature()) is not { } stamp)
                {
                    continue;
                }

                if (TimeStampTokens.IsTimeStamping(stamp.Authority))
                {
                    return stamp;
                }

                other ??= stamp;
            }
        }

        return other;
    }

    /// <summary>
    /// The signature time-stamp of the national algorithms (an RFC 3161 token in the unsigned attribute
    /// <c>signature-time-stamp</c> that .NET cannot verify) with the bytes it must stamp, this signer's signature value
    /// (RFC 5126 §6.1.1): the provider's library verifies it (review L12).
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The token and the bytes it stamps, or <see langword="null"/>.</returns>
    private static NationalStamp? NationalStampOf(SignerInfo signer)
    {
        foreach (var attribute in signer.UnsignedAttributes)
        {
            if (attribute.Oid.Value != Oids.SignatureTimeStamp)
            {
                continue;
            }

            foreach (var value in attribute.Values)
            {
                if (TimeStampTokens.IsNational(value.RawData) == true)
                {
                    return new NationalStamp(value.RawData, signer.GetSignature());
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The signature time-stamp of SHA-2 that carries no certificate of its service (an RFC 3161 token in the unsigned
    /// attribute <c>signature-time-stamp</c>; review R3-D02: the provider's library does not ask the service for its
    /// certificate, so the service leaves it out) with the bytes it must stamp, this signer's signature value. It is
    /// verified once the trust list is at hand, where its certificate is looked for (<see cref="StampedAsync"/>).
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The token and the bytes it stamps, or <see langword="null"/>.</returns>
    private static BareStamp? BareStampOf(SignerInfo signer)
    {
        foreach (var attribute in signer.UnsignedAttributes)
        {
            if (attribute.Oid.Value != Oids.SignatureTimeStamp)
            {
                continue;
            }

            foreach (var value in attribute.Values)
            {
                if (TimeStampTokens.IsBare(value.RawData))
                {
                    return new BareStamp(value.RawData, signer.GetSignature());
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The indexes of the signers a CMS file added to its previous version, when it keeps that version whole (review
    /// H2): every earlier signer with its very encoding — the signed attributes, the value and the unsigned attributes
    /// (a signature time-stamp, the validation data of CAdES-C or X Long, counter-signatures), which the value does not
    /// cover —, every certificate and every revocation entry of the previous version. The provider's library appends a
    /// signer without touching the earlier ones (the samples of every level keep them byte for byte).
    /// </summary>
    /// <param name="before">The previous version.</param>
    /// <param name="after">The file now.</param>
    /// <returns>The indexes of the new signers (in the order <see cref="SignedCms.SignerInfos"/> gives them), or
    /// <see langword="null"/> when the previous version is no CMS or anything of it is missing or changed.</returns>
    private static List<int>? Added(byte[] before, byte[] after)
    {
        if (Decode(before) is null || CmsParts.Read(before) is not { } was || CmsParts.Read(after) is not { } now)
        {
            return null;
        }

        if (!Keeps(was.Certificates, now.Certificates) || !Keeps(was.RevocationData, now.RevocationData))
        {
            return null;
        }

        var left = now.Signers.Select(static (encoding, index) => (Index: index, Encoding: encoding)).ToList();
        foreach (var earlier in was.Signers)
        {
            var match = left.FindIndex(n => n.Encoding.Span.SequenceEqual(earlier.Span));
            if (match < 0)
            {
                return null;
            }

            left.RemoveAt(match);
        }

        return [.. left.Select(static n => n.Index)];
    }

    /// <summary>
    /// Whether a set of encodings holds every encoding of an earlier one.
    /// </summary>
    /// <param name="earlier">The earlier encodings.</param>
    /// <param name="now">The encodings now.</param>
    /// <returns>Whether none is missing.</returns>
    private static bool Keeps(IReadOnlyList<ReadOnlyMemory<byte>> earlier, IReadOnlyList<ReadOnlyMemory<byte>> now)
    {
        var present = now.Select(static n => Convert.ToHexString(n.Span)).ToHashSet(StringComparer.Ordinal);
        return earlier.All(e => present.Contains(Convert.ToHexString(e.Span)));
    }

    /// <summary>
    /// Decodes a CMS container that is the whole of the bytes. <see cref="SignedCms"/> reads the first object and ignores
    /// what follows it, so the same signature with anything added behind it was another file to every digest of the
    /// cabinet — imported a second time as a new document — and a place for bytes nobody signed (security test of
    /// 2026-12-28, S9-01).
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The container, or <see langword="null"/> when the bytes are not CMS and nothing else.</returns>
    private static SignedCms? Decode(byte[] bytes)
    {
        try
        {
            AsnDecoder.ReadEncodedValue(bytes, AsnEncodingRules.BER, out _, out _, out var consumed);
            if (consumed != bytes.Length)
            {
                return null;
            }

            var cms = new SignedCms();
            cms.Decode(bytes);
            return cms;
        }
        catch (Exception exception) when (exception is CryptographicException or AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the four numbers of a PDF <c>/ByteRange [a b c d]</c>.
    /// </summary>
    /// <param name="pdf">The PDF.</param>
    /// <param name="start">Where the array may start (right after the key).</param>
    /// <returns>The numbers, or <see langword="null"/>.</returns>
    private static int[]? ByteRange(byte[] pdf, int start)
    {
        var open = Array.IndexOf(pdf, (byte)'[', start);
        var close = open < 0 ? -1 : Array.IndexOf(pdf, (byte)']', open);
        if (open < 0 || close < 0 || open - start > 16 || close - open > 128)
        {
            return null;
        }

        var parts = Encoding.ASCII.GetString(pdf, open + 1, close - open - 1).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        return numbers;
    }

    /// <summary>
    /// Reads the value of a PDF signature: the DER (or BER) object at the start of the hexadecimal string the byte range
    /// leaves out, without the padding after it.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range.</param>
    /// <returns>The value, or <see langword="null"/> when it cannot be read.</returns>
    private static byte[]? ContentsOf(byte[] pdf, PdfByteRange range)
    {
        try
        {
            var contents = Convert.FromHexString(Encoding.ASCII.GetString(pdf, range.FirstLength + 1, range.SecondOffset - range.FirstLength - 2));
            AsnDecoder.ReadEncodedValue(contents, AsnEncodingRules.BER, out _, out _, out var consumed);
            return contents[..consumed];
        }
        catch (Exception exception) when (exception is FormatException or AsnContentException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies the bytes a PDF signature covers.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Covered(byte[] pdf, PdfByteRange range)
    {
        var covered = new byte[range.FirstLength + range.SecondLength];
        pdf.AsSpan(0, range.FirstLength).CopyTo(covered);
        pdf.AsSpan(range.SecondOffset, range.SecondLength).CopyTo(covered.AsSpan(range.FirstLength));
        return covered;
    }

    /// <summary>
    /// Reads the document hash of a signed attribute <c>messageDigest</c>.
    /// </summary>
    /// <param name="value">The attribute's value.</param>
    /// <returns>The hash.</returns>
    private static byte[] DigestOf(AsnEncodedData value)
    {
        var digest = new Pkcs9MessageDigest();
        digest.CopyFrom(value);
        return digest.MessageDigest;
    }

    /// <summary>
    /// The values a certificate gives an attribute among its subject directory attributes.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>The first value of each occurrence; none when the extension cannot be read.</returns>
    private static List<string> DirectoryAttributes(X509Certificate2 certificate, string oid)
    {
        if (certificate.Extensions[SubjectDirectoryAttributesOid] is not { } extension)
        {
            return [];
        }

        try
        {
            var found = new List<string>();
            var attributes = new AsnReader(extension.RawData, AsnEncodingRules.BER).ReadSequence();
            while (attributes.HasData)
            {
                var attribute = attributes.ReadSequence();
                var type = attribute.ReadObjectIdentifier();
                var values = attribute.ReadSetOf();
                if (type == oid && values.HasData)
                {
                    found.Add(values.ReadCharacterString(values.PeekTag().TagValue switch
                    {
                        (int)UniversalTagNumber.UTF8String => UniversalTagNumber.UTF8String,
                        (int)UniversalTagNumber.IA5String => UniversalTagNumber.IA5String,
                        _ => UniversalTagNumber.PrintableString,
                    }).Trim());
                }
            }

            return found;
        }
        catch (AsnContentException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whose signature it must be: the person's, whose taxpayer number identifies them — a namesake's certificate carries
    /// another one, and a certificate without one cannot be tied to the account at all (review C1) —, or the organization's,
    /// whose code identifies it, when the evidence asks for a seal.
    /// </summary>
    /// <param name="certificate">The certificate: of a person or of a seal, as the evidence asks.</param>
    /// <param name="evidence">The evidence.</param>
    /// <returns>The refusal, or none.</returns>
    private static Error? OfAnother(X509Certificate2 certificate, SignatureEvidence evidence)
    {
        if (evidence.SealOf is { } organization)
        {
            return string.Equals(OrganizationCodeOf(certificate), organization, StringComparison.Ordinal)
                ? null
                : Error.Conflict(Texts.T("Це печатка іншої організації, або в її сертифікаті немає коду ЄДРПОУ. Потрібна печатка організації з кодом {0}.", organization), OtherOrganizationCode);
        }

        if (TaxNumberOf(certificate) is not { } carried)
        {
            return Refused("certificate_other_person", Texts.T("У сертифікаті ключа немає РНОКПП, тому підпис не можна пов'язати з Вашим обліковим записом. Підпишіть ключем, у сертифікаті якого є Ваш РНОКПП."));
        }

        return string.Equals(carried, evidence.TaxNumber, StringComparison.Ordinal)
            ? null
            : Refused("certificate_other_person", Texts.T("Сертифікат ключа видано іншій особі: РНОКПП у сертифікаті не збігається з указаним у картці працівника."));
    }

    /// <summary>
    /// The organization a verified seal names.
    /// </summary>
    /// <param name="code">Its code.</param>
    /// <param name="certificate">What the certificate says.</param>
    /// <returns>The organization, by the name of the certificate's owner when it names no organization apart.</returns>
    private static SealOwner OwnerOf(string code, SignerCertificate certificate)
    {
        var name = certificate.SubjectOrganization ?? certificate.SubjectFullName;
        return new SealOwner(code, name.Length > SealOwner.NameMaxLength ? name[..SealOwner.NameMaxLength] : name);
    }

    /// <summary>
    /// Why a certificate is no qualified signing certificate of a person (or none of a seal, when one is asked for): its key usage is neither digital signature nor
    /// non-repudiation, it is an authority's, a seal's or a web site's, its key is not one the server accepts, or it does
    /// not state that it is qualified (<see cref="QualifiedStatements"/>).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="asSeal">Whether it must be a seal's.</param>
    /// <returns>The refusal, or none.</returns>
    private static Error? Unqualified(X509Certificate2 certificate, bool asSeal)
    {
        var usage = certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
        if (usage is null || (usage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == X509KeyUsageFlags.None
            || ListedCertificates.MayIssue(certificate))
        {
            return Refused("certificate_usage", Texts.T("Сертифікат не призначений для підпису: оберіть ключ підпису, а не шифрування."));
        }

        if (asSeal && !QualifiedStatements.IsSeal(certificate))
        {
            return Refused("certificate_usage", Texts.T("Це не сертифікат електронної печатки. Маршрут просить печатку організації: оберіть її ключ, а не особистий ключ підпису."));
        }

        if (!asSeal && QualifiedStatements.IsForAnother(certificate))
        {
            return Refused("certificate_usage", Texts.T("Сертифікат видано для електронної печатки або вебсайту, а не для підпису. Підпишіть своїм особистим ключем."));
        }

        if (!SignatureAlgorithms.IsKey(certificate))
        {
            return WeakAlgorithm();
        }

        return QualifiedStatements.IsQualified(certificate)
            ? null
            : Refused("certificate_not_qualified", Texts.T("Сертифікат не є кваліфікованим. Підпишіть ключем, для якого надавач видав кваліфікований сертифікат."));
    }

    /// <summary>
    /// The refusal of a certificate that is not the invited person's: every number the author named must be in it, and once
    /// the person proved who they are, it must be the certificate of that proof. One message for every reason: it never tells
    /// which number was expected.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="described">What the cabinet keeps of it.</param>
    /// <param name="expected">Whose it must be.</param>
    /// <returns>The error, or <see langword="null"/> for the invited person's certificate.</returns>
    private static Error? ForeignToInvited(X509Certificate2 certificate, SignerCertificate described, ExpectedSigner expected)
    {
        if (expected.EuropeanIdentifier is { } identifier)
        {
            // The subject's serialNumber whole, as the provider wrote it: the attribute must stand there exactly once.
            return EveryAttribute(certificate.SubjectName, SerialNumberOid) is [var carried] && EuropeanIdentifier.Matches(carried, identifier)
                ? null
                : Refused("certificate_other_person", Texts.T("Цей ключ не належить особі, яку запросили підписати документ."));
        }

        var named = expected.TaxNumber is not null || expected.Edrpou is not null;
        var matches = named
            && (expected.TaxNumber is null || string.Equals(TaxNumberOf(certificate), expected.TaxNumber, StringComparison.Ordinal))
            && (expected.Edrpou is null || string.Equals(OrganizationCodeOf(certificate), expected.Edrpou, StringComparison.Ordinal))
            && (expected.SerialNumber is null
                || (string.Equals(described.SerialNumber, expected.SerialNumber, StringComparison.OrdinalIgnoreCase) && string.Equals(described.IssuerName, expected.Issuer, StringComparison.Ordinal)));
        return matches
            ? null
            : Refused("certificate_other_person", Texts.T("Цей ключ не належить особі, яку запросили підписати документ."));
    }

    /// <summary>
    /// Every value of an attribute of a distinguished name, also one that shares its relative name with other attributes (some
    /// providers in the EU write the given name, the surname and the serial number as one multi-valued name).
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>The values, in the order of the name; empty when the name cannot be read.</returns>
    private static List<string> EveryAttribute(X500DistinguishedName name, string oid)
    {
        var values = new List<string>();
        try
        {
            foreach (var relative in name.EnumerateRelativeDistinguishedNames())
            {
                if (!relative.HasMultipleElements)
                {
                    if (relative.GetSingleElementType().Value == oid && relative.GetSingleElementValue() is { } single)
                    {
                        values.Add(single);
                    }

                    continue;
                }

                var elements = new AsnReader(relative.RawData, AsnEncodingRules.DER).ReadSetOf();
                while (elements.HasData)
                {
                    var element = elements.ReadSequence();
                    var type = element.ReadObjectIdentifier();
                    var tag = element.PeekTag();
                    if (type == oid && tag.TagClass == TagClass.Universal)
                    {
                        values.Add(element.ReadCharacterString((UniversalTagNumber)tag.TagValue));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is AsnContentException or CryptographicException or ArgumentException)
        {
            return [];
        }

        return values;
    }

    /// <summary>
    /// An attribute of a distinguished name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>Its value, or null.</returns>
    private static string? Attribute(X500DistinguishedName name, string oid) => Attributes(name, oid).FirstOrDefault();

    /// <summary>
    /// The values of an attribute of a distinguished name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="oid">The attribute.</param>
    /// <returns>The values that say something.</returns>
    private static IEnumerable<string> Attributes(X500DistinguishedName name, string oid) =>
        name.EnumerateRelativeDistinguishedNames()
            .Where(static r => !r.HasMultipleElements)
            .Where(r => r.GetSingleElementType().Value == oid)
            .Select(static r => r.GetSingleElementValue())
            .OfType<string>()
            .Where(static v => !string.IsNullOrWhiteSpace(v));

    /// <summary>
    /// The refusal of a file that is not a signature the server can read.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Unreadable() => Refused("signature_unreadable", Texts.T("Не вдалося прочитати файл підпису. Підпишіть ще раз."));

    /// <summary>
    /// The refusal of a signature made for other bytes.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error OtherDocument() => Refused("signature_document_mismatch", Texts.T("Підпис зроблено для іншого документа: підпишіть поточну версію документа."));

    /// <summary>
    /// The refusal of an appended file that is not the previous version plus one signature.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NotThePrevious() => Refused("signature_chain", Texts.T("Файл підпису не містить попередніх підписів документа. Підпишіть останню версію ще раз."));

    /// <summary>
    /// The refusal of an ASiC container that holds something else than the cabinet's containers do.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error ForeignContainer() => Refused("signature_container", Texts.T("Контейнер ASiC містить зайві файли, неправильні назви або опис файлів, яких у ньому немає. Підпишіть документ ще раз."));

    /// <summary>
    /// The refusal of a key or a digest the server does not accept (<see cref="SignatureAlgorithms"/>).
    /// </summary>
    /// <returns>The error.</returns>
    private static Error WeakAlgorithm() => Refused("signature_algorithm", Texts.T("Алгоритм або довжина ключа не підходять для підпису: потрібен ключ ДСТУ 4145, ECDSA (P-256, P-384, P-521) або RSA від 2048 бітів."));

    /// <summary>
    /// The refusal of a signature whose signed attributes are not those of the standard or name another certificate.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Misnamed() => Refused("signature_invalid", Texts.T("Підпис зроблено не за стандартом CAdES: його підписані атрибути відсутні, повторюються або називають інший сертифікат."));

    /// <summary>
    /// The refusal of a revoked certificate.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Revoked() => Refused("certificate_revoked", Texts.T("Сертифікат ключа скасовано або заблоковано. Отримайте новий ключ у свого надавача."));

    /// <summary>
    /// The refusal of a certificate whose status is unknown.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error StatusUnknown() => Refused("certificate_status_unknown", Texts.T("Не вдалося перевірити статус сертифіката в його надавача. Спробуйте пізніше."));

    /// <summary>
    /// The refusal of a certificate of no provider of the trust list.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Untrusted() => Refused("certificate_untrusted", Texts.T("Сертифікат видав надавач, якого немає в Довірчому списку. Підпишіть ключем кваліфікованого надавача електронних довірчих послуг."));

    /// <summary>
    /// A refusal.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The message.</param>
    /// <returns>The error.</returns>
    private static Error Refused(string code, string message) => new(code, message, ErrorType.Validation);

    /// <summary>
    /// Whether a certificate holds a key of ДСТУ 4145 (signatures the provider's library verifies).
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsNational(X509Certificate2 certificate) => certificate.PublicKey.Oid.Value?.StartsWith(Dstu4145KeyPrefix, StringComparison.Ordinal) == true;

    /// <summary>
    /// Whether anything of the signature needs a national algorithm: its key, its digest, or the digest it names its certificate by.
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <returns>Whether software that knows only ECDSA, RSA and SHA-2 could not verify it.</returns>
    private static bool UsesNational(Found found)
        => IsNational(found.Certificate)
            || found.Xml?.Signature.IsNational == true
            || SignatureAlgorithms.IsNational(found.Signature?.DigestAlgorithm)
            || found.Signature?.Named is not null;

    /// <summary>
    /// The refusal of what the provider's library said.
    /// </summary>
    /// <param name="result">What the library said.</param>
    /// <returns>The refusal, or <see langword="null"/> when it verified the signature.</returns>
    private static Error? RefusalOf(NationalSignatureResult result) => result switch
    {
        NationalSignatureResult.Verified => null,
        NationalSignatureResult.Invalid => Refused("signature_invalid", Texts.T("Підпис недійсний: він не відповідає документу або ключу сертифіката.")),
        NationalSignatureResult.Untrusted => Untrusted(),
        NationalSignatureResult.Revoked => Revoked(),
        NationalSignatureResult.RevocationUnknown => StatusUnknown(),
        _ => Unverified(),
    };

    /// <summary>
    /// The refusal of what the check of a certificate against the trust list said.
    /// </summary>
    /// <param name="result">What it said.</param>
    /// <returns>The refusal, or <see langword="null"/> for a trusted certificate.</returns>
    private static Error? RefusalOf(CertificateTrustResult result) => result switch
    {
        CertificateTrustResult.Trusted => null,
        CertificateTrustResult.Revoked => Revoked(),
        CertificateTrustResult.RevocationUnknown => StatusUnknown(),
        _ => Untrusted(),
    };

    /// <summary>
    /// A signature the server could not verify itself: always refused (the server never keeps a signature only the
    /// signer's browser checked).
    /// </summary>
    /// <returns>The refusal.</returns>
    private static Error Unverified()
        => new("signature_unverifiable", Texts.T("Сервер зараз не може перевірити цей підпис: бібліотека перевірки національних алгоритмів не працює або зайнята. Спробуйте пізніше або зверніться до адміністратора."), ErrorType.Unavailable);

    /// <summary>
    /// The refusal of XML the checks did not finish (review R3-Q03): too complex to check (400, as an unreadable file),
    /// or a server busy with too many XML checks (503: try again; nothing is kept).
    /// </summary>
    /// <param name="check">How the checks ended.</param>
    /// <returns>The refusal.</returns>
    private static Error XmlRefusal(XadesCheck check) => check == XadesCheck.Busy
        ? new Error(BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте ще раз за хвилину."), ErrorType.Unavailable)
        : Refused("signature_unreadable", Texts.T("Підпис XML надто складний для перевірки на сервері: розмір, кількість елементів, вкладеність, кількість посилань або час перевірки перевищують межі."));

    /// <summary>
    /// Finds the new signature of an ASiC container or a XAdES file. Its XML is read within a budget
    /// (<see cref="XadesInspection"/>: the size of the signed files sets how many characters a file may have) in a turn
    /// of the XML checks; the signer of a signature of the national algorithms is named by the provider's library after
    /// the turn, so a wait for the library never holds one.
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private async Task<Result<Found>> FromXmlAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        var signedBytes = evidence.Files is { } files ? files.Sum(static f => (long)f.Length) : evidence.Document.Length;
        var budget = xadesInspection.Budget(signedBytes);
        var (check, read) = await xadesInspection.RunAsync(
            budget,
            () => evidence.Format == SignatureFormat.XAdES ? FromXmlFile(evidence, budget) : FromAsic(evidence, budget),
            cancellationToken);
        if (check != XadesCheck.Done || read is null)
        {
            return XmlRefusal(check);
        }

        if (!read.IsSuccess)
        {
            return read.Error;
        }

        if (read.Value.Xml is not { } xml)
        {
            return read.Value.Cms is { } cms ? cms : Unreadable();
        }

        // Before the provider's library sees anything of it: the library builds the signer's chain itself, from the whole
        // container (review R3-C02).
        var refusal = CheckCarried(xml.Carried) ?? (xml.Signature.IsNational ? CheckCarried(xml.ContainerCarried) : null);
        return refusal is not null ? refusal : await FromXadesAsync(xml, national, evidence.Priority, cancellationToken);
    }

    /// <summary>
    /// Finds the new PAdES signature: the PDF is the document (or the previous version) followed by one incremental
    /// update with exactly one signature, whose byte range covers the whole file but the signature itself.
    /// </summary>
    /// <param name="evidence">The evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signature found, or the refusal.</returns>
    private async Task<Result<Found>> FromPdfAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        var pdf = Bytes(evidence.Signed);
        var basis = evidence.Previous ?? evidence.Document;
        if (!pdf.AsSpan().StartsWith(basis.Span))
        {
            return evidence.Previous is null ? OtherDocument() : NotThePrevious();
        }

        var marker = "/ByteRange"u8.ToArray();
        var at = pdf.AsSpan(basis.Length).IndexOf(marker);
        if (at < 0)
        {
            return Refused("signature_signers", Texts.T("Файл має містити рівно один новий підпис."));
        }

        if (ByteRange(pdf, basis.Length + at + marker.Length) is not [0, var length1, var offset2, var length2]
            || length1 <= 0
            || offset2 <= length1 + 1
            || (long)offset2 + length2 > pdf.Length
            || pdf[length1] != '<'
            || pdf[offset2 - 1] != '>')
        {
            return Refused("signature_coverage", Texts.T("Підпис PDF охоплює не весь файл: підпишіть останню версію ще раз."));
        }

        // The bytes the new signature covers hold no other signature; what follows them is read below.
        if (pdf.AsSpan(basis.Length + at + marker.Length, offset2 + length2 - basis.Length - at - marker.Length).IndexOf(marker) >= 0)
        {
            return Refused("signature_signers", Texts.T("Файл має містити рівно один новий підпис."));
        }

        // The update may add the signature, not change what the signed version shows (review H2, R3-T01); after the
        // signed bytes only the long-term data of a B-LT or B-LTA signer may follow: the validation data (the document
        // security store) and document time-stamps, each added the same way. All of it is read through the
        // cross-reference within the limits of the PDF reading (R3-T02).
        var range = new PdfByteRange(length1, offset2, length2);
        var (verdict, part, stamps, revocation) = await pdfInspection.CheckAsync(pdf, basis.Length, range, cancellationToken);
        if (PdfRefusal(verdict, part) is { } refusal)
        {
            return refusal;
        }

        foreach (var stamp in stamps)
        {
            if (await CheckDocumentTimeStampAsync(pdf, stamp, evidence.Priority, cancellationToken) is { } refused)
            {
                return refused;
            }
        }

        if (ContentsOf(pdf, range) is not { } contents || Decode(contents) is not { SignerInfos.Count: 1 })
        {
            return Unreadable();
        }

        // The validation data of a PDF stands in its security store, for the signature and its time-stamps alike.
        var found = FromCms(contents, 0, Covered(pdf, range), dataChecked: true);
        return found.IsSuccess
            ? found.Value with { Validation = found.Value.Validation with { Revocation = revocation }, DocumentStamped = stamps.Count > 0 }
            : found;
    }

    /// <summary>
    /// Verifies a document time-stamp of a PAdES B-LTA signer (ETSI EN 319 142-1 §5.5): its structure was checked by
    /// <see cref="PdfInspection"/> (the byte range covers the whole file before it but its own value), so here the RFC
    /// 3161 token: its signature, its message imprint over the covered bytes and its authority — a time-stamping
    /// certificate that chains to the trust list at the time it states. A token of the national algorithms is verified
    /// by the provider's library. A time-stamp is no signer: it is not counted among the signatures.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="range">The byte range of the time-stamp.</param>
    /// <param name="priority">Whose turn comes first for the provider's library (the signature's).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> when the time-stamp is valid.</returns>
    private async Task<Error?> CheckDocumentTimeStampAsync(byte[] pdf, PdfByteRange range, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        var broken = Refused("signature_timestamp", Texts.T("Позначка часу документа пошкоджена або не відповідає файлу."));
        var untrusted = Refused("signature_timestamp_untrusted", Texts.T("Позначку часу документа видав надавач, якого немає в Довірчому списку."));
        if (ContentsOf(pdf, range) is not { } token || TimeStampTokens.IsNational(token) is not { } isNational)
        {
            return broken;
        }

        if (CheckCarried(CarriedCertificates.OfCms(token)) is not null)
        {
            return untrusted;
        }

        var covered = Covered(pdf, range);
        if (isNational)
        {
            return await national.VerifyTimeStampAsync(token, covered, priority, cancellationToken) switch
            {
                NationalSignatureResult.Verified => null,
                NationalSignatureResult.Invalid => broken,
                NationalSignatureResult.Untrusted or NationalSignatureResult.Revoked => untrusted,
                NationalSignatureResult.RevocationUnknown => StatusUnknown(),
                _ => Unverified(),
            };
        }

        // A token need not carry the certificate of its service (review R3-D02): the trust list has it, or the service is
        // one nobody recognises.
        var listed = trust.AllListed();
        if (TimeStampTokens.Verify(token, covered, listed) is not { } stamp || !TimeStampTokens.IsTimeStamping(stamp.Authority))
        {
            return TimeStampTokens.IsBare(token) && !TimeStampTokens.IsOfListedService(token, listed) ? untrusted : broken;
        }

        return await TrustOfAsync(stamp, cancellationToken) switch
        {
            CertificateTrustResult.Trusted => null,
            CertificateTrustResult.RevocationUnknown => StatusUnknown(),
            _ => untrusted,
        };
    }

    /// <summary>
    /// Whether the authority of a time-stamp the server verified is recognised: its certificate may issue time-stamps
    /// (<see cref="TimeStampTokens.MayStamp"/>) and chains to the trust list at the time it states.
    /// </summary>
    /// <param name="stamp">The time-stamp.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome (<see cref="CertificateTrustResult.Untrusted"/> for a certificate that may not).</returns>
    private async Task<CertificateTrustResult> TrustOfAsync(TimeStamp stamp, CancellationToken cancellationToken)
        => TimeStampTokens.MayStamp(stamp.Authority, trust.IsListed(stamp.Authority))
            ? await trust.CheckAsync(stamp.Authority, stamp.Extra, stamp.At, cancellationToken)
            : CertificateTrustResult.Untrusted;

    /// <summary>
    /// Checks the signature found: the certificates it carries, the signer's (qualified, for signing, the signer's, in
    /// force at the signing time), then the signature itself here or by the library on the server, then the level it
    /// really has.
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="evidence">The evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The verified signature, or the refusal.</returns>
    private async Task<Result<VerifiedSignature>> CheckAsync(Found found, SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        // The library verifies a container of the national algorithms whole, so whatever any signature file of it carries counts
        // (review R3-C02).
        var certificate = found.Certificate;
        if (evidence.International && UsesNational(found))
        {
            return Refused("signature_algorithm_international", Texts.T("Цей документ підписують для отримувачів у ЄС, а підпис використовує національний алгоритм (ДСТУ або ГОСТ), якого європейські програми не читають. Підпишіть ключем ECDSA або RSA: його видають українські надавачі електронних довірчих послуг."));
        }

        if ((CheckCarried(found.Carried) ?? (IsNational(certificate) ? CheckCarried(found.ContainerCarried) : null)) is { } foreign)
        {
            return foreign;
        }

        if (Unqualified(certificate, evidence.SealOf is not null) is { } unqualified)
        {
            return unqualified;
        }

        var described = Describe(certificate);
        if ((evidence.Invited is { } invited ? ForeignToInvited(certificate, described, invited) : OfAnother(certificate, evidence)) is { } otherPerson)
        {
            return otherPerson;
        }

        // A verified time-stamp of a trusted authority is the best evidence of the time — .NET verifies one of SHA-2,
        // the provider's library one of the national algorithms (review L12: the time of a ДСТУ signature no longer
        // comes from the signer's clock when it carries a stamp) —; then the time the signer's library put into the
        // signature (bounded below); else the moment of receipt. A stamp that does not verify, or whose authority
        // the trust list does not name, decides nothing.
        // A statement of a taxpayer number is judged at its receipt (review R2-W03: its challenge bounds when it was
        // signed, so the browser's clock decides nothing).
        var (stampedAt, stampProblem, unrecognised) = evidence.AtReceipt ? new Stamping(null) : await StampedAsync(found, evidence.Priority, cancellationToken);
        var signedAt = evidence.AtReceipt ? evidence.Now : stampedAt ?? found.SigningTime ?? evidence.Now;

        if (!evidence.AtReceipt && (signedAt < evidence.NotBefore || signedAt > evidence.NotAfter))
        {
            return Refused("signature_time", Texts.T("Час підпису не відповідає документу: підпишіть поточну версію документа."));
        }

        if (signedAt < described.ValidFrom || signedAt > described.ValidTo)
        {
            return Refused("certificate_expired", Texts.T("На час підпису сертифікат ключа не був чинним. Підпишіть ключем із чинним сертифікатом."));
        }

        if (await CheckValueAsync(found, evidence, signedAt, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var (level, archiveUnrecognised, levelProblem) = await LevelOfAsync(found, evidence, stampedAt is not null, cancellationToken);
        if (levelProblem is not null)
        {
            return levelProblem;
        }

        if (evidence.Level is { } required && !SignatureChain.IsAtLeast(level, required))
        {
            // A stamp whose authority did not answer is no low signature: the same file may pass in a minute.
            if (stampedAt is null && stampProblem is { } unknown)
            {
                return unknown;
            }

            // A valid stamp of a service nobody recognises stays so however often the person signs (review R3-C01).
            return unrecognised || archiveUnrecognised
                ? Refused("signature_level", Texts.T("Підпис має рівень {0}, а документ підписують на рівні {1}: службу позначок часу надавача не визнано. Її сертифіката немає в Довірчому списку, його скасовано або він не призначений для позначок часу. Повторне підписання не допоможе: підпишіть ключем іншого надавача або зверніться до адміністратора.", level, required))
                : Refused("signature_level", Texts.T("Підпис має рівень {0}, а документ підписують на рівні {1}. Підпишіть ще раз: сервер позначок часу або статусу сертифіката надавача міг не відповісти.", level, required));
        }

        // The route's level is asked of the signature without its archive time-stamps, as ever; they only raise what is kept.
        var (archived, brokenArchive) = await CheckArchiveAsync(found, evidence, cancellationToken);
        if (brokenArchive is not null)
        {
            return brokenArchive;
        }

        return new VerifiedSignature(described, signedAt, SignatureCheck.Server, SignatureLevels.CadesArchived(level, found.Validation, archived, certificate), evidence.SealOf is { } code ? OwnerOf(code, described) : null);
    }

    /// <summary>
    /// Verifies the signature found over what it signs, and its certificate's chain to the trust list: here for SHA-2 with an RSA or ECDSA
    /// key, by the provider's library for the national algorithms.
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="evidence">The evidence.</param>
    /// <param name="signedAt">The signing time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> for a valid signature.</returns>
    private async Task<Error?> CheckValueAsync(Found found, SignatureEvidence evidence, DateTimeOffset signedAt, CancellationToken cancellationToken)
    {
        var certificate = found.Certificate;

        // The library verifies an ASiC container of the national algorithms as a whole: the signature inside (CAdES or
        // XAdES), the manifest of ASiC-E and the digests it gives of the data files.
        if (evidence.Format is SignatureFormat.AsicS or SignatureFormat.AsicE && IsNational(certificate))
        {
            var container = evidence.Container ?? new NationalContainer(Bytes(evidence.Signed));
            return RefusalOf(await national.VerifyAsicAsync(container, certificate, found.Extra, evidence.Priority, cancellationToken));
        }

        if (found.Xml is { } xml)
        {
            return await CheckXmlAsync(found, xml, signedAt, evidence.Priority, cancellationToken);
        }

        if (found.Signature is not { } signature)
        {
            return Unverified();
        }

        // A signature of a national key names its certificate to the library that verifies it; of any other key nobody but the
        // server would compare a national digest of the certificate (review R3-C03).
        if (signature.Named is { } named && !IsNational(certificate) && await CheckNameAsync(named, certificate, evidence.Priority, cancellationToken) is { } misnamed)
        {
            return misnamed;
        }

        if (Sha2.TryGetValue(signature.DigestAlgorithm, out var hash))
        {
            if (signature.MessageDigest is null || !CryptographicOperations.FixedTimeEquals(hash(signature.Data), signature.MessageDigest))
            {
                return OtherDocument();
            }

            if (VerifiableKeys.Contains(certificate.PublicKey.Oid.Value ?? string.Empty))
            {
                try
                {
                    var check = new SignedCms(new ContentInfo(signature.Data), detached: true);
                    check.Decode(signature.Detached);
                    check.SignerInfos[0].CheckSignature(verifySignatureOnly: true);
                }
                catch (CryptographicException)
                {
                    return Refused("signature_invalid", Texts.T("Підпис недійсний: він не відповідає документу або ключу сертифіката."));
                }

                return RefusalOf(await trust.CheckAsync(certificate, found.Extra, signedAt, cancellationToken)) ?? (signature.DataChecked ? null : Unverified());
            }
        }
        else if (!National.Contains(signature.DigestAlgorithm))
        {
            return Refused("signature_algorithm", Texts.T("Невідомий алгоритм гешування підпису."));
        }

        return RefusalOf(await national.VerifyAsync(signature.Detached, signature.Data, certificate, evidence.Priority, cancellationToken)) ?? (signature.DataChecked ? null : Unverified());
    }

    /// <summary>
    /// Compares the digest of the national algorithms by which a signature names its certificate, computed by the provider's
    /// library (review R3-C03).
    /// </summary>
    /// <param name="named">The digest the signature gives.</param>
    /// <param name="certificate">The signer's certificate.</param>
    /// <param name="priority">Whose turn comes first at the library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> when it is the certificate's.</returns>
    private async Task<Error?> CheckNameAsync(CertificateDigest named, X509Certificate2 certificate, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        if (!National.Contains(named.Algorithm))
        {
            return Refused("signature_algorithm", Texts.T("Невідомий алгоритм гешування підпису."));
        }

        if (await national.HashAsync(named.Algorithm, certificate.RawData, priority, cancellationToken) is not { } digest)
        {
            return Unverified();
        }

        return CryptographicOperations.FixedTimeEquals(digest, named.Value) ? null : Misnamed();
    }

    /// <summary>
    /// The refusal of a signature that carries an authority's certificate of its own making (audit SIG-04): whatever certification
    /// authority a signature brings must be, byte for byte, one of the trust list (<see cref="ICertificateTrust.MayBeCarried"/>).
    /// It is asked before the provider's library sees the signature, for every format.
    /// </summary>
    /// <param name="carried">The certificates the signature carries, or <see langword="null"/> when what carries them cannot be read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? CheckCarried(IReadOnlyList<byte[]>? carried)
    {
        if (carried is null)
        {
            return Unreadable();
        }

        try
        {
            return carried.DistinctBy(static c => Convert.ToHexString(SHA256.HashData(c)), StringComparer.Ordinal).All(c => trust.MayBeCarried(X509CertificateLoader.LoadCertificate(c)))
                ? null
                : Untrusted();
        }
        catch (CryptographicException)
        {
            return Unreadable();
        }
    }

    /// <summary>
    /// The time a trusted time-stamp of the signature certifies: one .NET verified, whose authority chains to the trust
    /// list, or one of the national algorithms the provider's library verified (its signature, its message imprint over the
    /// signature value and an authority that chains to the trust list). A token that carries no certificate of its
    /// service is verified here with the one the trust list holds (review R3-D02), then judged like any other.
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="priority">Whose turn comes first for the provider's library (the signature's).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the time-stamp says.</returns>
    private async Task<Stamping> StampedAsync(Found found, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        // A token without the certificate of its service names a certificate of the trust list or is one of a service
        // nobody recognises, which signing again does not change.
        var verified = found.Stamp;
        var unnamed = false;
        if (verified is null && found.BareStamp is { } bare)
        {
            var listed = trust.AllListed();
            verified = TimeStampTokens.Verify(bare.Token, bare.Covered, listed);
            unnamed = verified is null && !TimeStampTokens.IsOfListedService(bare.Token, listed);
        }

        if (verified is { } stamp)
        {
            return await TrustOfAsync(stamp, cancellationToken) switch
            {
                CertificateTrustResult.Trusted => new Stamping(stamp.At),
                CertificateTrustResult.RevocationUnknown => new Stamping(null, StatusUnknown()),
                _ => new Stamping(null, Unrecognised: true),
            };
        }

        if (found.NationalStamp is not { } token)
        {
            return new Stamping(null, Unrecognised: unnamed);
        }

        return await national.VerifyTimeStampAsync(token.Token, token.Covered, priority, cancellationToken) switch
        {
            NationalSignatureResult.Verified => new Stamping(TimeStampTokens.TimeOf(token.Token)),
            NationalSignatureResult.RevocationUnknown => new Stamping(null, StatusUnknown()),
            NationalSignatureResult.Unavailable => new Stamping(null, Unverified()),
            NationalSignatureResult.Untrusted or NationalSignatureResult.Revoked => new Stamping(null, Unrecognised: true),
            _ => new Stamping(null),
        };
    }

    /// <summary>
    /// The level of a signature already verified (<see cref="SignatureLevels"/>).
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="evidence">The evidence.</param>
    /// <param name="stamped">Whether a trusted time-stamp stands on it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The level, and whether it would be higher had the service of an archive time-stamp been recognised; or why it cannot
    /// be told now (the server is busy with other XML signatures).</returns>
    private async Task<(string Level, bool Unrecognised, Error? Problem)> LevelOfAsync(Found found, SignatureEvidence evidence, bool stamped, CancellationToken cancellationToken)
    {
        if (found.Xml is null && evidence.Format != SignatureFormat.PAdES)
        {
            return (SignatureLevels.Cades(stamped, found.Validation, found.Certificate), false, null);
        }

        var longTerm = stamped && (found.Xml is null || found.Validation.HasCertificates) && found.Validation.Covers(found.Certificate);
        var (archived, unrecognised) = (found.DocumentStamped, false);
        Error? problem = null;
        if (longTerm && !archived && found.Xml is { } xml)
        {
            (archived, unrecognised, problem) = await IsArchivedAsync(xml, evidence.Priority, cancellationToken);
        }

        return (SignatureLevels.Baseline(stamped, longTerm, longTerm && archived), unrecognised, problem);
    }

    /// <summary>
    /// Verifies an XML signature (XAdES) found: here for SHA-2 with an RSA or ECDSA key, then its certificate's chain to
    /// the trust list at the signing time; one of the national algorithms by the provider's library on the server. The
    /// verification here is a second turn of the XML checks within the same budget (a deadline of its own).
    /// </summary>
    /// <param name="found">The signature found.</param>
    /// <param name="xml">The XML signature.</param>
    /// <param name="signedAt">The signing time.</param>
    /// <param name="priority">Whose turn comes first at the provider's library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> for a valid signature.</returns>
    private async Task<Error?> CheckXmlAsync(Found found, XmlSigned xml, DateTimeOffset signedAt, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        if (xml.Signature.IsVerifiableHere)
        {
            var (check, valid) = await xadesInspection.RunAsync(xml.Signature.Budget, () => xml.Signature.VerifyHere(xml.Binding), cancellationToken);
            if (check != XadesCheck.Done)
            {
                return XmlRefusal(check);
            }

            return valid
                ? RefusalOf(await trust.CheckAsync(found.Certificate, found.Extra, signedAt, cancellationToken))
                : Refused("signature_invalid", Texts.T("Підпис недійсний: він не відповідає документу або ключу сертифіката."));
        }

        if (!IsNational(found.Certificate))
        {
            return Refused("signature_algorithm", Texts.T("Невідомий алгоритм підпису."));
        }

        return RefusalOf(await national.VerifyXmlAsync(xml.File, xml.Signature.Index, xml.Binding.Outside, found.Certificate, found.Extra, priority, cancellationToken));
    }

    /// <summary>
    /// A signature found in a file.
    /// </summary>
    /// <param name="Certificate">The signer's certificate.</param>
    /// <param name="Extra">The other certificates the signature carries.</param>
    /// <param name="SigningTime">The signing time the signature names.</param>
    /// <param name="Signature">The CMS signature and the bytes it signs; <see langword="null"/> for XAdES.</param>
    private sealed record Found(X509Certificate2 Certificate, X509Certificate2Collection Extra, DateTimeOffset? SigningTime, SignedBytes? Signature)
    {
        /// <summary>
        /// Gets the signature time-stamp the server verified itself, if the signature carries one (its authority is not judged yet).
        /// </summary>
        public TimeStamp? Stamp { get; init; }

        /// <summary>
        /// Gets the signature time-stamp of the national algorithms, for the provider's library to verify.
        /// </summary>
        public NationalStamp? NationalStamp { get; init; }

        /// <summary>
        /// Gets the signature time-stamp of SHA-2 that carries no certificate of its service, verified once the trust list is
        /// at hand.
        /// </summary>
        public BareStamp? BareStamp { get; init; }

        /// <summary>
        /// Gets the XML signature (XAdES) and what it signs, for a signature of that kind.
        /// </summary>
        public XmlSigned? Xml { get; init; }

        /// <summary>
        /// Gets the value of a CMS signature; that of an XML one is in <see cref="Xml"/>.
        /// </summary>
        public byte[]? Value { get; init; }

        /// <summary>
        /// Gets every certificate the signature carries anywhere, or <see langword="null"/> when they cannot be read.
        /// </summary>
        public IReadOnlyList<byte[]>? Carried { get; init; }

        /// <summary>
        /// Gets every certificate the signature files of its container carry together (none without a container), or
        /// <see langword="null"/> when they cannot be read.
        /// </summary>
        public IReadOnlyList<byte[]>? ContainerCarried { get; init; } = [];

        /// <summary>
        /// Gets the validation data of the signature.
        /// </summary>
        public ValidationData Validation { get; init; } = new();

        /// <summary>
        /// Gets where the signature stands when it carries archive time-stamps of CAdES, not verified yet.
        /// </summary>
        public Archived? Archive { get; init; }

        /// <summary>
        /// Gets a value indicating whether a verified document time-stamp follows the signature (PAdES).
        /// </summary>
        public bool DocumentStamped { get; init; }
    }

    /// <summary>
    /// An XML signature with the files its references stand for.
    /// </summary>
    /// <param name="Signature">The signature.</param>
    /// <param name="Binding">What its references to outside files stand for.</param>
    /// <param name="File">The XML file that holds it (the library verifies it in its file).</param>
    private sealed record XmlSigned(XadesSignature Signature, XadesSignature.Binding Binding, byte[] File);

    /// <summary>
    /// What the XML checks read of an ASiC container or a XAdES file within their budget: a CMS signature found, or an
    /// XML signature whose signer is named afterwards.
    /// </summary>
    /// <param name="Cms">The CMS signature found in a container.</param>
    /// <param name="Xml">The XML signature read.</param>
    private sealed record Reading(Found? Cms, XmlRead? Xml)
    {
        /// <summary>
        /// The reading of a CMS signature found in a container (or its refusal).
        /// </summary>
        /// <param name="found">The signature found, or the refusal.</param>
        /// <param name="carried">Every certificate the container's signature files carry.</param>
        /// <returns>The reading, or the refusal.</returns>
        public static Result<Reading> Of(Result<Found> found, IReadOnlyList<byte[]>? carried)
            => found.IsSuccess ? new Reading(found.Value with { ContainerCarried = carried }, null) : found.Error;
    }

    /// <summary>
    /// An XML signature read within the budget, before its signer is named.
    /// </summary>
    /// <param name="Signature">The signature.</param>
    /// <param name="Binding">What its references stand for; <see langword="null"/> when it signs other files.</param>
    /// <param name="File">The XML file that holds it.</param>
    /// <param name="Stamp">Its signature time-stamp, when the server verified one itself.</param>
    private sealed record XmlRead(XadesSignature Signature, XadesSignature.Binding? Binding, byte[] File, TimeStamp? Stamp)
    {
        /// <summary>
        /// Gets its signature time-stamp of the national algorithms, for the provider's library to verify.
        /// </summary>
        public NationalStamp? NationalStamp { get; init; }

        /// <summary>
        /// Gets its signature time-stamp of SHA-2 that carries no certificate of its service, verified once the trust list is
        /// at hand.
        /// </summary>
        public BareStamp? BareStamp { get; init; }

        /// <summary>
        /// Gets every certificate the signature carries anywhere, or <see langword="null"/> when they cannot be read.
        /// </summary>
        public IReadOnlyList<byte[]>? Carried { get; init; }

        /// <summary>
        /// Gets every certificate the signature files of its container carry together (none without a container), or
        /// <see langword="null"/> when they cannot be read.
        /// </summary>
        public IReadOnlyList<byte[]>? ContainerCarried { get; init; } = [];

        /// <summary>
        /// Gets its validation data.
        /// </summary>
        public ValidationData Validation { get; init; } = new();
    }

    /// <summary>
    /// What the signature time-stamp of a signature says.
    /// </summary>
    /// <param name="At">The time a trusted time-stamp certifies, or <see langword="null"/> without one.</param>
    /// <param name="Problem">What to tell the signer of a stamp that could not be judged now (the authority or the library did not
    /// answer).</param>
    /// <param name="Unrecognised">Whether the stamp is one of a service that is not recognised: its certificate is not of the
    /// trust list, is revoked or is not for time-stamps.</param>
    private sealed record Stamping(DateTimeOffset? At, Error? Problem = null, bool Unrecognised = false);

    /// <summary>
    /// A signature time-stamp of the national algorithms, not verified yet.
    /// </summary>
    /// <param name="Token">The RFC 3161 token.</param>
    /// <param name="Covered">The bytes it must stamp: the signature value (CAdES) or the canonical <c>ds:SignatureValue</c>
    /// element (XAdES).</param>
    private sealed record NationalStamp(byte[] Token, byte[] Covered);

    /// <summary>
    /// A signature time-stamp of SHA-2 whose token carries no certificate of its service (review R3-D02), not verified yet:
    /// the certificate is looked for in the trust list.
    /// </summary>
    /// <param name="Token">The RFC 3161 token.</param>
    /// <param name="Covered">The bytes it must stamp: the signature value (CAdES) or the canonical <c>ds:SignatureValue</c>
    /// element (XAdES).</param>
    private sealed record BareStamp(byte[] Token, byte[] Covered);

    /// <summary>
    /// A CMS signature with the bytes it signs.
    /// </summary>
    /// <param name="Detached">The detached single-signer CMS.</param>
    /// <param name="Data">The signed bytes.</param>
    /// <param name="DigestAlgorithm">The digest algorithm.</param>
    /// <param name="MessageDigest">The signed digest of the bytes.</param>
    /// <param name="DataChecked">Whether the bytes are known to stand for the document.</param>
    /// <param name="Named">The digest of the signer's certificate nobody compared yet (of the national algorithms), or <see langword="null"/>.</param>
    private sealed record SignedBytes(byte[] Detached, byte[] Data, string DigestAlgorithm, byte[]? MessageDigest, bool DataChecked, CertificateDigest? Named);
}
