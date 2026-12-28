using System.Collections.Concurrent;
using System.Formats.Asn1;
using System.Net.Http.Headers;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Asks a certification authority whether a certificate is in force now (audit SIG-05). .NET's own check looks first
/// into revocation lists it keeps (on Linux a cached list answers before OCSP is asked), so a certificate revoked an hour
/// ago stayed good for days. Here every signer's certificate is asked about by OCSP each time:
/// <list type="bullet">
/// <item><description>the request carries a random nonce; an answer that repeats another one is refused, and one that repeats none
/// (some responders do not) must be of the last <see cref="LongestAgeUnproven"/>, since it may be an old one sent again;</description></item>
/// <item><description>the answer must be signed by the certificate's issuer, by a responder the issuer authorized (RFC 6960 §4.2.2.2)
/// or by the issuer's own responder of the trust list, and speak of this very certificate;</description></item>
/// <item><description>a revocation list is asked for only when the certificate names no OCSP server, downloaded anew, verified, and
/// of an end-entity certificate no older than <see cref="LongestAge"/>.</description></item>
/// </list>
/// Anything else — no answer, an error, an old or foreign one — leaves the state unknown, and the signature is refused
/// for now. The state of the certificates the trust list itself holds, byte for byte — the authorities' and those of
/// their time-stamping services and responders —, changes rarely and is remembered for <see cref="ListedKept"/> once it
/// was good (review R3-C06: a time-stamping service was asked about for every signature, so while the server of the one
/// authority that certifies the services was silent nobody could sign with a time-stamp). A signer's certificate is
/// none of them. The addresses come from certificates that chain to the trust list; the client connects to public
/// addresses only and follows no redirect.
/// </summary>
/// <param name="clients">The HTTP clients.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class CertificateStatus(IHttpClientFactory clients, TimeProvider timeProvider, ILogger<CertificateStatus> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "certificate-status";

    /// <summary>
    /// How long one request may take.
    /// </summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How old the state of a signer's certificate may be (an answer made now may still tell what a list of yesterday
    /// said).
    /// </summary>
    public static readonly TimeSpan LongestAge = TimeSpan.FromHours(24);

    /// <summary>
    /// How old it may be in an answer without our nonce. The providers' responders answer with the state of the moment.
    /// </summary>
    public static readonly TimeSpan LongestAgeUnproven = TimeSpan.FromHours(1);

    /// <summary>
    /// How long the good state of a certificate the trust list holds is remembered.
    /// </summary>
    public static readonly TimeSpan ListedKept = TimeSpan.FromHours(1);

    /// <summary>
    /// The extended key usage of an OCSP responder.
    /// </summary>
    private const string OcspSigningOid = "1.3.6.1.5.5.7.3.9";

    /// <summary>
    /// The CRL distribution points extension.
    /// </summary>
    private const string DistributionPointsOid = "2.5.29.31";

    /// <summary>
    /// The most bytes of an OCSP answer.
    /// </summary>
    private const int MaxAnswer = 256 * 1024;

    /// <summary>
    /// The most bytes of a revocation list.
    /// </summary>
    private const int MaxList = 20 * 1024 * 1024;

    /// <summary>
    /// How far the clock of an authority may be from the server's.
    /// </summary>
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Until when the good state of each listed certificate stands, by its fingerprint.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _listed = new(StringComparer.Ordinal);

    /// <summary>
    /// Checks every certificate of a chain but its root.
    /// </summary>
    /// <param name="chain">The chain, from the certificate to its root.</param>
    /// <param name="listed">The certificates of the trust list (the responders' among them).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="CertificateTrustResult.Trusted"/>, <see cref="CertificateTrustResult.Revoked"/> or
    /// <see cref="CertificateTrustResult.RevocationUnknown"/>.</returns>
    public Task<CertificateTrustResult> CheckAsync(IReadOnlyList<X509Certificate2> chain, ListedCertificates listed, CancellationToken cancellationToken)
        => CheckAsync(chain, listed, null, cancellationToken);

    /// <summary>
    /// Checks every certificate of a chain but its root by the same rules and keeps the answers that decided it. A listed
    /// certificate whose good state is remembered is asked about again then: the answer itself is wanted.
    /// </summary>
    /// <param name="chain">The chain, from the certificate to its root.</param>
    /// <param name="listed">The certificates of the trust list (the responders' among them).</param>
    /// <param name="evidence">Takes the verified answers and lists, byte for byte, and the certificates of the responders; or
    /// <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="CertificateTrustResult.Trusted"/>, <see cref="CertificateTrustResult.Revoked"/> or
    /// <see cref="CertificateTrustResult.RevocationUnknown"/>.</returns>
    public async Task<CertificateTrustResult> CheckAsync(IReadOnlyList<X509Certificate2> chain, ListedCertificates listed, CertificateEvidence? evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(listed);
        var result = CertificateTrustResult.Trusted;
        for (var i = 0; i + 1 < chain.Count; i++)
        {
            var state = await CheckOneAsync(chain[i], chain[i + 1], listed, evidence, cancellationToken);
            if (state == CertificateTrustResult.Revoked)
            {
                return state;
            }

            if (state != CertificateTrustResult.Trusted)
            {
                result = state;
            }
        }

        return result;
    }

    /// <summary>
    /// Writes an OCSP request about one certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">Its issuer.</param>
    /// <param name="nonce">The nonce.</param>
    /// <returns>The request (DER).</returns>
    internal static byte[] Request(X509Certificate2 certificate, X509Certificate2 issuer, byte[] nonce)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            using (writer.PushSequence())
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.3.14.3.2.26");
                    writer.WriteNull();
                }

                var (name, key) = Identify(issuer);
                writer.WriteOctetString(name);
                writer.WriteOctetString(key);
                writer.WriteInteger(certificate.SerialNumberBytes.Span);
            }

            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 2)))
            using (writer.PushSequence())
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(OcspAnswer.NonceOid);
                using (writer.PushOctetString())
                {
                    writer.WriteOctetString(nonce);
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// How OCSP names an issuer: the SHA-1 digests of its name and key. They only identify it (every responder knows this
    /// form, RFC 6960 §B.1); nothing is trusted because of them.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <returns>The digests.</returns>
    internal static (byte[] Name, byte[] Key) Identify(X509Certificate2 issuer)
    {
#pragma warning disable CA5350, S4790 // An identifier of the protocol, no protection: the answer's own signature decides.
        return (SHA1.HashData(issuer.SubjectName.RawData), SHA1.HashData(issuer.PublicKey.EncodedKeyValue.RawData));
#pragma warning restore CA5350, S4790
    }

    /// <summary>
    /// The OCSP servers a certificate names.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The addresses.</returns>
    private static List<Uri> OcspServers(X509Certificate2 certificate)
    {
        if (certificate.Extensions[Oids.AuthorityInformationAccess] is not { } extension)
        {
            return [];
        }

        try
        {
            return Addresses(new X509AuthorityInformationAccessExtension(extension.RawData, extension.Critical).EnumerateOcspUris());
        }
        catch (CryptographicException)
        {
            return [];
        }
    }

    /// <summary>
    /// The addresses of the revocation lists a certificate names.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The addresses.</returns>
    private static List<Uri> ListAddresses(X509Certificate2 certificate)
    {
        var found = new List<string>();
        if (certificate.Extensions[DistributionPointsOid] is not { } extension)
        {
            return [];
        }

        try
        {
            var points = new AsnReader(extension.RawData, AsnEncodingRules.BER).ReadSequence();
            while (points.HasData)
            {
                // DistributionPoint: [0] distributionPoint { [0] fullName { [6] address } }; a point split by reasons is left out.
                var point = points.ReadSequence();
                if (!point.HasData || point.PeekTag() is not { TagClass: TagClass.ContextSpecific, TagValue: 0 })
                {
                    continue;
                }

                var name = point.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0));
                if (point.HasData || name.PeekTag() is not { TagClass: TagClass.ContextSpecific, TagValue: 0 })
                {
                    continue;
                }

                var names = name.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0));
                while (names.HasData)
                {
                    if (names.PeekTag() is { TagClass: TagClass.ContextSpecific, TagValue: 6 })
                    {
                        found.Add(names.ReadCharacterString(UniversalTagNumber.IA5String, new Asn1Tag(TagClass.ContextSpecific, 6)));
                    }
                    else
                    {
                        names.ReadEncodedValue();
                    }
                }
            }
        }
        catch (AsnContentException)
        {
            return [];
        }

        return Addresses(found);
    }

    /// <summary>
    /// The web addresses among those a certificate names (LDAP and others are left out).
    /// </summary>
    /// <param name="addresses">The addresses.</param>
    /// <returns>The first few of them.</returns>
    private static List<Uri> Addresses(IEnumerable<string> addresses)
        => addresses.Select(static a => Uri.TryCreate(a, UriKind.Absolute, out var uri) ? uri : null)
            .OfType<Uri>()
            .Where(static u => (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) && u.UserInfo.Length == 0)
            .Take(3)
            .ToList();

    /// <summary>
    /// The certificate that may answer for an issuer and signed this answer: the issuer itself; a responder the issuer
    /// certified for it (the OCSP signing usage, in force); or a responder of the trust list of the issuer's own
    /// organization (the providers' responders the central certification body certified).
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="issuer">The issuer.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>That certificate, or <see langword="null"/> when none of them signed it.</returns>
    private static X509Certificate2? FindResponder(OcspAnswer answer, X509Certificate2 issuer, ListedCertificates listed, DateTimeOffset now)
    {
        if (answer.Encoding.VerifiedBy(issuer) == true)
        {
            return issuer;
        }

        var organization = OrganizationOf(issuer);
        return answer.Certificates().Concat(listed.All).FirstOrDefault(c =>
            c.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(static u => u.EnhancedKeyUsages.OfType<Oid>().Any(static o => o.Value == OcspSigningOid))
            && c.NotBefore <= now.LocalDateTime && c.NotAfter >= now.LocalDateTime
            && ((c.IssuerName.RawData.AsSpan().SequenceEqual(issuer.SubjectName.RawData) && SignedEncoding.Read(c.RawData)?.VerifiedBy(issuer) == true)
                || (organization is not null && listed.Contains(c) && string.Equals(OrganizationOf(c), organization, StringComparison.OrdinalIgnoreCase)))
            && answer.Encoding.VerifiedBy(c) == true);
    }

    /// <summary>
    /// The organization a certificate names as its subject.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The organization, or <see langword="null"/>.</returns>
    private static string? OrganizationOf(X509Certificate2 certificate)
    {
        try
        {
            return certificate.SubjectName.EnumerateRelativeDistinguishedNames()
                .FirstOrDefault(static n => !n.HasMultipleElements && n.GetSingleElementType().Value == Oids.OrganizationName)?.GetSingleElementValue();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Logs a server that gave no usable answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="serial">The certificate's serial number.</param>
    /// <param name="host">The server.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The status of certificate {Serial} could not be learned from {Host}: {Reason}")]
    private static partial void LogNoStatus(ILogger logger, string serial, string host, string reason);

    /// <summary>
    /// Checks one certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">Its issuer.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <param name="evidence">Takes what decided the outcome, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<CertificateTrustResult> CheckOneAsync(
        X509Certificate2 certificate,
        X509Certificate2 issuer,
        ListedCertificates listed,
        CertificateEvidence? evidence,
        CancellationToken cancellationToken)
    {
        var isListed = listed.Contains(certificate);
        var authority = isListed && ListedCertificates.IsAuthority(certificate);
        var fingerprint = isListed ? certificate.GetCertHashString(HashAlgorithmName.SHA256) : string.Empty;
        if (isListed && evidence is null && _listed.TryGetValue(fingerprint, out var until) && until > timeProvider.GetUtcNow())
        {
            return CertificateTrustResult.Trusted;
        }

        var servers = OcspServers(certificate);
        var result = CertificateTrustResult.RevocationUnknown;
        foreach (var server in servers)
        {
            result = await AskAsync(server, certificate, issuer, listed, evidence, cancellationToken);
            if (result != CertificateTrustResult.RevocationUnknown)
            {
                break;
            }
        }

        // A list may be days behind what OCSP knows: of a signer's certificate it decides only when there is no OCSP to
        // ask. An authority's certificate is itself on the trust list, so a list in force will do.
        if (result == CertificateTrustResult.RevocationUnknown && (servers.Count == 0 || authority))
        {
            foreach (var address in ListAddresses(certificate))
            {
                result = await ReadListAsync(address, certificate, issuer, authority, evidence, cancellationToken);
                if (result != CertificateTrustResult.RevocationUnknown)
                {
                    break;
                }
            }
        }

        if (isListed && result == CertificateTrustResult.Trusted)
        {
            _listed[fingerprint] = timeProvider.GetUtcNow() + ListedKept;
        }

        return result;
    }

    /// <summary>
    /// Asks an OCSP server about a certificate.
    /// </summary>
    /// <param name="server">The server.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">Its issuer.</param>
    /// <param name="listed">The certificates of the trust list.</param>
    /// <param name="evidence">Takes a good answer and the responder's certificate, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<CertificateTrustResult> AskAsync(
        Uri server,
        X509Certificate2 certificate,
        X509Certificate2 issuer,
        ListedCertificates listed,
        CertificateEvidence? evidence,
        CancellationToken cancellationToken)
    {
        var nonce = RandomNumberGenerator.GetBytes(16);
        using var body = new ByteArrayContent(Request(certificate, issuer, nonce));
        body.Headers.ContentType = new MediaTypeHeaderValue("application/ocsp-request");
        using var request = new HttpRequestMessage(HttpMethod.Post, server) { Content = body };
        if (await SendAsync(request, certificate, MaxAnswer, cancellationToken) is not { } bytes)
        {
            return CertificateTrustResult.RevocationUnknown;
        }

        var now = timeProvider.GetUtcNow();
        var (name, key) = Identify(issuer);
        var serial = new BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: false, isBigEndian: true);
        var answer = OcspAnswer.Read(bytes);
        var state = answer?.Statuses.FirstOrDefault(s => s.Serial == serial && s.IssuerName.AsSpan().SequenceEqual(name) && s.IssuerKey.AsSpan().SequenceEqual(key));
        X509Certificate2? responder = null;
        string? problem = null;
        if (answer is null)
        {
            problem = "no successful OCSP answer";
        }
        else if (state is null)
        {
            problem = "the answer is about another certificate";
        }
        else if (answer.Nonce is { } repeated && !repeated.AsSpan().SequenceEqual(nonce))
        {
            problem = "the answer repeats another request's nonce";
        }
        else if (state.ThisUpdate > now + Skew || state.NextUpdate < now - Skew || state.ThisUpdate < now - (answer.Nonce is null ? LongestAgeUnproven : LongestAge))
        {
            problem = "the answer is not in force or too old";
        }
        else if ((responder = FindResponder(answer, issuer, listed, now)) is null)
        {
            problem = "nobody who may answer for the issuer signed the answer";
        }
        else if (!state.Good && !state.Revoked)
        {
            problem = "the authority does not know the certificate";
        }

        if (problem is not null)
        {
            LogNoStatus(logger, certificate.SerialNumber, server.Host, problem);
            return CertificateTrustResult.RevocationUnknown;
        }

        if (state!.Revoked)
        {
            return CertificateTrustResult.Revoked;
        }

        if (evidence is not null)
        {
            // A responder certified by another authority than the issuer needs a chain of its own.
            evidence.OcspAnswers.Add(bytes);
            evidence.Add(responder!);
            foreach (var link in CertificateChains.Check(responder!, answer!.Certificates(), listed.Authorities, now).Chain)
            {
                evidence.Add(link);
            }
        }

        return CertificateTrustResult.Trusted;
    }

    /// <summary>
    /// Downloads a revocation list and looks a certificate up in it.
    /// </summary>
    /// <param name="address">The list's address.</param>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">Its issuer, who signs the list.</param>
    /// <param name="authority">Whether the certificate is a listed authority's (its issuer publishes lists rarely).</param>
    /// <param name="evidence">Takes a list that decided, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<CertificateTrustResult> ReadListAsync(
        Uri address,
        X509Certificate2 certificate,
        X509Certificate2 issuer,
        bool authority,
        CertificateEvidence? evidence,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (await SendAsync(request, certificate, MaxList, cancellationToken) is not { } bytes)
        {
            return CertificateTrustResult.RevocationUnknown;
        }

        var now = timeProvider.GetUtcNow();
        if (RevocationList.Read(bytes) is not { } list || !list.IsOfIssuerOf(certificate) || list.Encoding.VerifiedBy(issuer) != true)
        {
            LogNoStatus(logger, certificate.SerialNumber, address.Host, "no revocation list of the issuer");
            return CertificateTrustResult.RevocationUnknown;
        }

        if (list.Revoked.Contains(new BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: false, isBigEndian: true)))
        {
            return CertificateTrustResult.Revoked;
        }

        if (list.IsPartial || list.ThisUpdate > now + Skew || !(list.NextUpdate >= now) || (!authority && list.ThisUpdate < now - LongestAge))
        {
            LogNoStatus(logger, certificate.SerialNumber, address.Host, "the revocation list is partial, not in force or too old");
            return CertificateTrustResult.RevocationUnknown;
        }

        evidence?.RevocationLists.Add(bytes);
        return CertificateTrustResult.Trusted;
    }

    /// <summary>
    /// Sends a request and reads the answer within the size limit.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="certificate">The certificate it is about (for the log).</param>
    /// <param name="limit">The most bytes of the answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, or <see langword="null"/> when there is none.</returns>
    private async Task<byte[]?> SendAsync(HttpRequestMessage request, X509Certificate2 certificate, int limit, CancellationToken cancellationToken)
    {
        var host = request.RequestUri!.Host;
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            client.MaxResponseContentBufferSize = limit;
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            LogNoStatus(logger, certificate.SerialNumber, host, $"HTTP {(int)response.StatusCode}");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogNoStatus(logger, certificate.SerialNumber, host, exception.GetType().Name);
        }

        return null;
    }
}
