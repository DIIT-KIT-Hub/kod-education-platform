using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Infrastructure.Net;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Verifies signatures of the national algorithms on the server with the IIT library (<see cref="IitLibrary"/>): the
/// signature value over the document's bytes, the signer's certificate chain to a CA certificate of the trust list
/// (the library's store holds those and nothing else) and, when <see cref="SigningOptions.CheckRevocation"/> is on,
/// the certificate's status from the OCSP server of its CA (the access points of the trust list). Before the library
/// sees a signature, the server checks what it can itself: the issuer is a CA of the trust list, the addresses the
/// certificate names are servers of the providers, and every certificate but the signer's is taken out of the
/// signature, so the chain is built from the store only. One call at a time (the library keeps global state), the
/// signatures of documents first (<see cref="IitGate"/>): the check and the status at the CA are two turns, so a signer
/// of a document waiting behind a signature of the file signing tool gets the library between them. A container is read
/// and verified a signature a turn, so one with many signatures holds nobody longer than one of them takes (review R3-E02).
/// <para>
/// The library is kept from connecting anywhere on its own (review R3-V04): it works offline, without OCSP, time-stamp,
/// LDAP, CMP servers or a proxy. It keeps to that but in one place, found on 2026-12-28: an XML signature (XAdES, in an ASiC
/// container too) without validation data makes it ask the OCSP server of the signer's CA whatever the settings say, and
/// before it compares the value. So such a check starts only when none of the servers it may ask leads to an internal
/// address (<see cref="MayBeAskedAsync"/>), and one without an answer verifies nothing (<see cref="ValueOutcome"/>). The one
/// call taken online on purpose is the status of a
/// certificate the server checked itself (<see cref="StatusOfAsync"/>, with <see cref="SigningOptions.CheckRevocation"/>):
/// only then is the library taken online, for that call, and only after every OCSP server it may ask for that
/// certificate — the access point the trust list gives its CA (each one a plain host name and port,
/// <see cref="AccessPoint"/>) and the addresses the certificate names (servers of the providers) — resolved to public
/// addresses only (<see cref="ResolvesToPublicAsync"/>, like the relay's <see cref="PublicAddresses"/>); the library's own
/// timeout bounds the request. A library that could not be taken offline again is never used again.
/// </para>
/// </summary>
/// <param name="store">The trust list.</param>
/// <param name="options">The signing options.</param>
/// <param name="environment">The host environment (relative paths).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class IitSignatureVerifier(
    TrustListStore store,
    IOptions<SigningOptions> options,
    IWebHostEnvironment environment,
    ILogger<IitSignatureVerifier> logger) : INationalSignatures
{
    /// <summary>
    /// How long a verification of a document waits for the library while another one holds it (an OCSP server that
    /// answers slowly): past it the signature is refused as unverifiable for now (503) instead of every signing of the
    /// cabinet queuing behind it (review R3-N03).
    /// </summary>
    private static readonly TimeSpan GateWait = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long a signature of the file signing tool waits for the library: it gives way to documents and gives up
    /// sooner.
    /// </summary>
    private static readonly TimeSpan LowPriorityWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Lets one call at a time use the library, the signatures of documents first.
    /// </summary>
    private readonly IitGate _gate = new();

    /// <summary>
    /// The OCSP access points of each trust list snapshot that are plain host names and ports (read once per snapshot).
    /// </summary>
    private readonly ConditionalWeakTable<TrustList, List<(string Issuer, string Address, string Port)>> _accessPoints = [];

    /// <summary>
    /// The library once it started.
    /// </summary>
    private IitLibrary? _library;

    /// <summary>
    /// The trust list whose certificates the library's store holds.
    /// </summary>
    private TrustList? _stored;

    /// <summary>
    /// Whether the start was tried (it is not repeated: a fixed installation needs a restart).
    /// </summary>
    private bool _started;

    /// <summary>
    /// Why the library is not available.
    /// </summary>
    private string _problem = "not started";

    /// <summary>
    /// Gets what looks up the addresses of a host (the tests name their own).
    /// </summary>
    internal Func<string, CancellationToken, Task<IPAddress[]>> Resolver { get; init; } = Dns.GetHostAddressesAsync;

    /// <summary>
    /// The state for the operator: whether the verification is on, whether it starts and takes the CA certificates
    /// of the current trust list, and why not.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    public async Task<(bool Configured, bool Ready, string Detail)> StateAsync(CancellationToken cancellationToken)
    {
        var list = store.Current;
        var configured = options.Value.Iit.Enabled;
        if (!await _gate.TryEnterAsync(NationalSignaturePriority.High, GateWait, cancellationToken))
        {
            // Busy verifying: the state of the last call stands.
            return (configured, _library is not null && _stored is not null, "busy verifying a signature");
        }

        try
        {
            if (Start() is not { } library)
            {
                return (configured, false, _problem);
            }

            return Stock(library, list)
                ? (configured, true, $"{IitLibrary.FileName} in {LibraryFolder()}, {list.CertificateCount} CA certificates in the store")
                : (configured, false, _problem);
        }
        finally
        {
            _gate.Exit();
        }
    }

    /// <inheritdoc />
    public async Task<NationalSignatureState> DescribeAsync(CancellationToken cancellationToken)
    {
        var (configured, ready, detail) = await StateAsync(cancellationToken);
        return new NationalSignatureState(configured && ready, detail);
    }

    /// <inheritdoc />
    public async Task<NationalSignatureResult> VerifyAsync(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(signer);
        var list = store.Current;
        if (!IssuedByListed(signer, list) || !NamesProviderServers(signer, list))
        {
            return NationalSignatureResult.Untrusted;
        }

        if (OnlySigner(signature, signer) is not { } stripped)
        {
            return NationalSignatureResult.Invalid;
        }

        // The unsigned attributes keep what the signature holds for its validation: no authority of its own making.
        if (!CarriesOnlyListed(CarriedCertificates.OfCms(stripped), list))
        {
            return NationalSignatureResult.Untrusted;
        }

        var checkedSignature = await InTurnAsync(priority, list, library => VerifyValue(library, stripped, document, signer), cancellationToken);
        return checkedSignature == NationalSignatureResult.Verified ? await StatusOfAsync(priority, list, signer, cancellationToken) : checkedSignature;
    }

    /// <inheritdoc />
    public async Task<NationalSignatureResult> VerifyXmlAsync(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(carried);
        var list = store.Current;
        if (!IssuedByListed(signer, list) || !NamesProviderServers(signer, list))
        {
            return NationalSignatureResult.Untrusted;
        }

        // An XML signature cannot be rewritten without its certificates (they may be signed too): the library takes
        // the ones it carries, so none of them may lead it to a server that is no provider's.
        if (carried.Any(certificate => !MayCarry(certificate, list)))
        {
            return NationalSignatureResult.Untrusted;
        }

        if (!await MayBeAskedAsync(signer, list, cancellationToken))
        {
            return NationalSignatureResult.Unavailable;
        }

        var checkedSignature = await InTurnAsync(
            priority,
            list,
            library =>
            {
                var error = library.VerifyXades(xml, index, references, out var verified);
                return Checked(library, error, verified, signer);
            },
            cancellationToken);
        return checkedSignature == NationalSignatureResult.Verified ? await StatusOfAsync(priority, list, signer, cancellationToken) : checkedSignature;
    }

    /// <inheritdoc />
    public async Task<NationalSignatureResult> VerifyAsicAsync(NationalContainer container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(carried);
        var list = store.Current;
        if (!IssuedByListed(signer, list) || !NamesProviderServers(signer, list) || carried.Any(certificate => !MayCarry(certificate, list)))
        {
            return NationalSignatureResult.Untrusted;
        }

        if (container.OutcomeOf(signer) is { } known)
        {
            return known;
        }

        if (!await MayBeAskedAsync(signer, list, cancellationToken))
        {
            return NationalSignatureResult.Unavailable;
        }

        var (outcome, certificates) = await ReadSignersAsync(container, priority, list, cancellationToken);
        if (outcome != NationalSignatureResult.Verified)
        {
            return outcome;
        }

        // Every signature of the certificate, each in a turn of its own: the library keeps nothing of the container between
        // its calls.
        outcome = NationalSignatureResult.Invalid;
        for (var index = 0; index < certificates.Count; index++)
        {
            if (!certificates[index].AsSpan().SequenceEqual(signer.RawDataMemory.Span))
            {
                continue;
            }

            var at = index;
            outcome = await InTurnAsync(priority, list, library => VerifyAsicSignature(library, container.Content, at, signer), cancellationToken);
            if (outcome != NationalSignatureResult.Verified)
            {
                break;
            }
        }

        return container.Keep(signer, outcome == NationalSignatureResult.Verified ? await StatusOfAsync(priority, list, signer, cancellationToken) : outcome);
    }

    /// <inheritdoc />
    public async Task<X509Certificate2?> XmlSignerAsync(byte[] xml, int index, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(xml);
        X509Certificate2? signer = null;
        NationalSignatureResult Step(IitLibrary library)
        {
            var error = library.XadesSigner(xml, index, out var certificate);
            if (error != IitLibrary.ErrorNone || certificate.Length == 0)
            {
                LogLibraryError(logger, "signer", library.Describe(error));
                return NationalSignatureResult.Invalid;
            }

            try
            {
                signer = X509CertificateLoader.LoadCertificate(certificate);
            }
            catch (CryptographicException)
            {
                return NationalSignatureResult.Invalid;
            }

            return NationalSignatureResult.Verified;
        }

        await InTurnAsync(priority, store.Current, Step, cancellationToken);
        return signer;
    }

    /// <inheritdoc />
    public async Task<NationalSignatureResult> VerifyTimeStampAsync(byte[] token, byte[]? data, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        var list = store.Current;
        var listed = ListedCertificates.Of(list);
        if (TimeStampTokens.Detach(token, listed.All) is not { } parts
            || !Rfc3161TimestampTokenInfo.TryDecode(parts.Content, out var info, out _))
        {
            return NationalSignatureResult.Invalid;
        }

        // The authority's certificate of the trust list itself (as the IIT tokens name it) may name the central
        // certification body's servers; one the token brings must name the providers' only. Beside the time-stamping usage it may
        // have others, critical or not, as the providers write it (review R3-C01).
        var authority = parts.Authority;
        if (!TimeStampTokens.IsTimeStamping(authority) || !SignatureAlgorithms.IsDigest(info.HashAlgorithmId.Value) || !SignatureAlgorithms.IsKey(authority) || !IssuedByListed(authority, list) || (!listed.Contains(authority) && !NamesProviderServers(authority, list))
            || !CarriesOnlyListed(CarriedCertificates.OfCms(parts.Detached), list))
        {
            return NationalSignatureResult.Untrusted;
        }

        var checkedToken = await InTurnAsync(
            priority,
            list,
            library => data is null || (ImprintOf(library, info.HashAlgorithmId.Value, data) is { } imprint && CryptographicOperations.FixedTimeEquals(imprint, info.GetMessageHash().Span))
                ? VerifyValue(library, parts.Detached, parts.Content, authority)
                : NationalSignatureResult.Invalid,
            cancellationToken);
        return checkedToken == NationalSignatureResult.Verified ? await StatusOfAsync(priority, list, authority, cancellationToken) : checkedToken;
    }

    /// <inheritdoc />
    public async Task<byte[]?> HashAsync(string algorithm, byte[] data, NationalSignaturePriority priority, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        byte[]? digest = null;
        NationalSignatureResult Step(IitLibrary library)
        {
            digest = ImprintOf(library, algorithm, data);
            return digest is null ? NationalSignatureResult.Unavailable : NationalSignatureResult.Verified;
        }

        await InTurnAsync(priority, store.Current, Step, cancellationToken);
        return digest;
    }

    /// <summary>
    /// What an error of the verification means.
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The outcome.</returns>
    internal static NationalSignatureResult Outcome(int error) => error switch
    {
        IitLibrary.ErrorBadSignature or IitLibrary.ErrorMalformed => NationalSignatureResult.Invalid,
        IitLibrary.ErrorBadCertificate or IitLibrary.ErrorCertificateNotFound or IitLibrary.ErrorInvalidCertificateTime => NationalSignatureResult.Untrusted,
        IitLibrary.ErrorCertificateInCrl or IitLibrary.ErrorCertificateBadByOcsp => NationalSignatureResult.Revoked,

        // No valid revocation list, a failed or bad OCSP answer, the OCSP server's certificate missing or invalid, a
        // failed request or download.
        0x0037 or 0x0051 or 0x0052 or 0x0054 or 0x0055 or 0x0005 or 0x000A or 0x000D => NationalSignatureResult.RevocationUnknown,
        _ => NationalSignatureResult.Unavailable,
    };

    /// <summary>
    /// What an error of the check of a signature's value means. An error about the certificate's status there is no answer
    /// about the value: the status is a question of its own, asked only once the value is verified, so the signature counts as
    /// not verified, never as a verified one of an unknown status (an import would take that for a confirmed signature).
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The outcome.</returns>
    internal static NationalSignatureResult ValueOutcome(int error) =>
        Outcome(error) is var outcome && outcome == NationalSignatureResult.RevocationUnknown ? NationalSignatureResult.Unavailable : outcome;

    /// <summary>
    /// The library's algorithm of a hash identifier of the national algorithms (ГОСТ 34.311, ДСТУ 7564 of 256, 384 and
    /// 512 bits).
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>The algorithm, or <see langword="null"/> for another one.</returns>
    internal static int? LibraryHash(string? oid) => oid switch
    {
        Oids.Gost34311 => 1,
        Oids.Kupyna256 => 7,
        Oids.Kupyna384 => 8,
        Oids.Kupyna512 => 9,
        _ => null,
    };

    /// <summary>
    /// Whether two serial numbers (hexadecimal, as the library and .NET write them) are the same.
    /// </summary>
    /// <param name="library">The library's.</param>
    /// <param name="certificate">The certificate's.</param>
    /// <returns>The result.</returns>
    internal static bool SameSerial(string library, string certificate)
    {
        static string Normalize(string serial) => new string([.. serial.Where(char.IsAsciiHexDigit)]).TrimStart('0').ToUpperInvariant();
        var left = Normalize(library);
        return left.Length > 0 && left == Normalize(certificate);
    }

    /// <summary>
    /// An OCSP access point of the trust list as the library may be given it (review R3-V04): a plain host name with a dot
    /// and an optional path of plain characters — no scheme, user, port, query or anything else a URL parser could read
    /// another host from — and a port number (80 when the list names none).
    /// </summary>
    /// <param name="address">The address (<c>ocspAccessPointAddress</c>, e.g. <c>ca.tax.gov.ua/services/ocsp/</c>).</param>
    /// <param name="port">The port (<c>ocspAccessPointPort</c>).</param>
    /// <returns>The address and port, or <see langword="null"/> for anything else.</returns>
    internal static (string Address, string Port)? AccessPoint(string? address, string? port)
    {
        if (address is null || TrustList.HostOf(address) is null || !PlainAddress().IsMatch(address))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(port))
        {
            return (address, "80");
        }

        return int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is > 0 and <= 65535
            ? (address, number.ToString(CultureInfo.InvariantCulture))
            : null;
    }

    /// <summary>
    /// The hosts the library may ask about a certificate's status: the access point of its CA in the trust list and the
    /// OCSP addresses the certificate names.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="accessPoints">The access points of the trust list.</param>
    /// <returns>The hosts, or <see langword="null"/> when the certificate's addresses cannot be read.</returns>
    internal static List<string>? HostsAskedFor(X509Certificate2 certificate, IEnumerable<(string Issuer, string Address, string Port)> accessPoints)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(accessPoints);
        var issuer = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: true);
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var point in accessPoints.Where(p => string.Equals(p.Issuer, issuer, StringComparison.Ordinal)))
        {
            if (TrustList.HostOf(point.Address) is { } host)
            {
                hosts.Add(host);
            }
        }

        if (certificate.Extensions[Oids.AuthorityInformationAccess] is { } extension)
        {
            try
            {
                foreach (var address in new X509AuthorityInformationAccessExtension(extension.RawData, extension.Critical).EnumerateOcspUris())
                {
                    if (TrustList.HostOf(address) is not { } host)
                    {
                        return null;
                    }

                    hosts.Add(host);
                }
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        return [.. hosts];
    }

    /// <summary>
    /// Whether every host resolves, and only to public addresses (no loopback, private, link-local or other internal
    /// network; <see cref="PublicAddresses.IsPublic"/>): the library connects by itself to whichever address it picks, so
    /// a name with one internal address among public ones is refused too.
    /// </summary>
    /// <param name="hosts">The hosts.</param>
    /// <param name="resolve">Resolves a host (within a time limit).</param>
    /// <returns>Whether they all do.</returns>
    internal static async Task<bool> ResolvesToPublicAsync(IEnumerable<string> hosts, Func<string, Task<IPAddress[]>> resolve)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        ArgumentNullException.ThrowIfNull(resolve);
        foreach (var host in hosts)
        {
            IPAddress[] addresses;
            try
            {
                addresses = await resolve(host);
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
            {
                return false;
            }

            if (addresses.Length == 0 || !Array.TrueForAll(addresses, PublicAddresses.IsPublic))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether no host leads to an internal address: unlike <see cref="ResolvesToPublicAsync"/>, a name that does not exist
    /// is no obstacle, since nothing can be asked there (the provider of an old signature with validation data of its own may
    /// be gone). A name server that does not answer leaves the question open, so nothing is asked then.
    /// </summary>
    /// <param name="hosts">The hosts.</param>
    /// <param name="resolve">Resolves a host (within a time limit).</param>
    /// <returns>Whether none does.</returns>
    internal static async Task<bool> LeadsNowhereInsideAsync(IEnumerable<string> hosts, Func<string, Task<IPAddress[]>> resolve)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        ArgumentNullException.ThrowIfNull(resolve);
        foreach (var host in hosts)
        {
            try
            {
                if (!Array.TrueForAll(await resolve(host), PublicAddresses.IsPublic))
                {
                    return false;
                }
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData)
            {
                // No such name: the library finds nobody to ask either.
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The signature with no certificate but the signer's (the chain then comes from the library's store only).
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <returns>The signature, or null when it cannot be re-encoded.</returns>
    internal static byte[]? OnlySigner(byte[] signature, X509Certificate2 signer)
    {
        try
        {
            var cms = new SignedCms();
            cms.Decode(signature);
            foreach (var certificate in cms.Certificates.Cast<X509Certificate2>().ToList())
            {
                if (!certificate.RawDataMemory.Span.SequenceEqual(signer.RawDataMemory.Span))
                {
                    cms.RemoveCertificate(certificate);
                }
            }

            return cms.Encode();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the certificate's issuer is a CA of the trust list (<see cref="ListedCertificates.IssuersOf"/>): by name and
    /// key identifier, and by the CA's signature where the server can verify it.
    /// </summary>
    /// <param name="certificate">The signer's certificate.</param>
    /// <param name="list">The trust list.</param>
    /// <returns>The result.</returns>
    private static bool IssuedByListed(X509Certificate2 certificate, TrustList list) => ListedCertificates.Of(list).IssuersOf(certificate).Any();

    /// <summary>
    /// Whether a list of carried certificates holds no certification authority that is not the trust list's.
    /// </summary>
    /// <param name="carried">The certificates, or <see langword="null"/> when what carries them could not be walked.</param>
    /// <param name="list">The trust list.</param>
    /// <returns>Whether it does.</returns>
    private static bool CarriesOnlyListed(IReadOnlyList<byte[]>? carried, TrustList list)
    {
        if (carried is null)
        {
            return false;
        }

        var listed = ListedCertificates.Of(list);
        try
        {
            return carried.All(raw => listed.MayBeCarried(X509CertificateLoader.LoadCertificate(raw)));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// The OCSP access points of the providers (each CA name with its provider's server), only those that are plain host
    /// names and ports (<see cref="AccessPoint"/>); the others are logged and left out, so the library is never given an
    /// address of another form.
    /// </summary>
    /// <param name="providers">The provider list (<c>CAs.json</c>).</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The access points.</returns>
    private static List<(string Issuer, string Address, string Port)> AccessPoints(byte[] providers, ILogger logger)
    {
        using var document = JsonDocument.Parse(providers);
        var result = new List<(string, string, string)>();
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var address = entry.TryGetProperty("ocspAccessPointAddress", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            if (string.IsNullOrWhiteSpace(address) || !entry.TryGetProperty("issuerCNs", out var names) || names.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var port = entry.TryGetProperty("ocspAccessPointPort", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            if (AccessPoint(address, port) is not { } point)
            {
                LogAccessPointSkipped(logger, address, port ?? string.Empty);
                continue;
            }

            foreach (var name in names.EnumerateArray())
            {
                if (name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } issuer)
                {
                    result.Add((issuer, point.Address, point.Port));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Throws when a call of the library failed.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="error">The error code.</param>
    /// <param name="what">What was done.</param>
    /// <exception cref="InvalidOperationException">The call failed.</exception>
    private static void Require(IitLibrary library, int error, string what)
    {
        if (error != IitLibrary.ErrorNone)
        {
            throw new InvalidOperationException($"Could not {what}: {library.Describe(error)}");
        }
    }

    /// <summary>
    /// Removes store folders no library uses any more (a folder still held open stays until a later sweep).
    /// </summary>
    /// <param name="folders">The folders.</param>
    private static void Sweep(IEnumerable<string> folders)
    {
        foreach (var folder in folders.ToList())
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Held open or already gone: the next sweep tries again.
            }
        }
    }

    /// <summary>
    /// Whether the process a store folder (<c>p{id}</c>) belongs to is still running.
    /// </summary>
    /// <param name="name">The folder's name.</param>
    /// <returns>The result (a name that is no process's counts as running: it is not ours to remove).</returns>
    private static bool Running(string name)
    {
        if (!int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return true;
        }

        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// What to check when the library did not start on Linux while <c>LD_LIBRARY_PATH</c> does not name its folder: the
    /// library's loader looks for its modules there, as CI and the systemd unit of <c>docs/DEPLOYMENT.md</c> set it.
    /// </summary>
    /// <param name="folder">The folder of the modules.</param>
    /// <returns>The hint, or an empty text.</returns>
    private static string LibraryPathHint(string folder)
    {
        if (!OperatingSystem.IsLinux())
        {
            return string.Empty;
        }

        var paths = (Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);
        return paths.Any(p => string.Equals(Path.TrimEndingDirectorySeparator(p), Path.TrimEndingDirectorySeparator(folder), StringComparison.Ordinal))
            ? string.Empty
            : $" (LD_LIBRARY_PATH does not name {folder}: docs/DEPLOYMENT.md)";
    }

    /// <summary>
    /// Logs a start that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">The reason.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The IIT library did not start: {Reason}; signatures of the national algorithms are kept and not counted")]
    private static partial void LogStartFailed(ILogger logger, string reason);

    /// <summary>
    /// Logs a start.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="folder">The folder of the library.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The IIT library started from {Folder}: signatures of the national algorithms are verified on the server")]
    private static partial void LogStarted(ILogger logger, string folder);

    /// <summary>
    /// Logs the caches of the library removed before it was loaded.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    /// <param name="folder">The folder of the library.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} cache files of the IIT library from {Folder}: the library computes its tables again")]
    private static partial void LogCachesRemoved(ILogger logger, int count, string folder);

    /// <summary>
    /// Logs an unexpected error of the library.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="error">The library's error.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The IIT library failed to {Operation}: {Error}")]
    private static partial void LogLibraryError(ILogger logger, string operation, string error);

    /// <summary>
    /// Logs a verification that did not get the library in time.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="seconds">How long it waited.</param>
    /// <param name="priority">Whose turn it waited for.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The IIT library was busy for {Seconds} s (a slow OCSP server?): the signature ({Priority} priority) was refused as unverifiable for now")]
    private static partial void LogBusy(ILogger logger, double seconds, NationalSignaturePriority priority);

    /// <summary>
    /// Logs a verification by another certificate than the signature's.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="verified">The serial the library verified with.</param>
    /// <param name="carried">The serial of the certificate in the signature.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The IIT library verified a signature with certificate {Verified}, not with the certificate it carries ({Carried})")]
    private static partial void LogOtherSigner(ILogger logger, string verified, string carried);

    /// <summary>
    /// Logs an OCSP access point of the trust list the library is not given.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="address">The address.</param>
    /// <param name="port">The port.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The OCSP access point {Address} (port {Port}) of the trust list is no plain host name and port: the IIT library is not given it")]
    private static partial void LogAccessPointSkipped(ILogger logger, string address, string port);

    /// <summary>
    /// Logs a status that was not asked because a server the library would ask has no public address.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="serial">The certificate's serial number.</param>
    /// <param name="hosts">The servers.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The status of certificate {Serial} was not asked: an OCSP server the IIT library would ask ({Hosts}) does not resolve, or not only to public addresses")]
    private static partial void LogNotPublic(ILogger logger, string serial, string hosts);

    /// <summary>
    /// Logs a signature that was not given to the library because a server it would ask has an internal address.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="serial">The certificate's serial number.</param>
    /// <param name="hosts">The servers.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A signature with certificate {Serial} was not given to the IIT library: an OCSP server it would ask ({Hosts}) leads to an address that is not public, or its name could not be looked up")]
    private static partial void LogMayNotBeAsked(ILogger logger, string serial, string hosts);

    /// <summary>
    /// Logs a library that could not be taken offline again after a status: it is not used any more.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="error">The library's error.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The IIT library could not be taken offline again after an OCSP request ({Error}): it is not used until the server restarts, signatures of the national algorithms are refused as unverifiable")]
    private static partial void LogStayedOnline(ILogger logger, string error);

    /// <summary>
    /// The addresses an access point or a certificate may name: a host with a dot and a path of plain characters.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?(?:/[A-Za-z0-9._~/-]*)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainAddress();

    /// <summary>
    /// Runs one step with the library: waits for the turn of the priority, starts the library and stocks its store with
    /// the trust list.
    /// </summary>
    /// <param name="priority">Whose turn it is.</param>
    /// <param name="list">The trust list.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// Its outcome, or <see cref="NationalSignatureResult.Unavailable"/> when the turn did not come in time or the library
    /// does not work.
    /// </returns>
    private async Task<NationalSignatureResult> InTurnAsync(NationalSignaturePriority priority, TrustList list, Func<IitLibrary, NationalSignatureResult> step, CancellationToken cancellationToken)
    {
        var wait = priority == NationalSignaturePriority.High ? GateWait : LowPriorityWait;
        if (!await _gate.TryEnterAsync(priority, wait, cancellationToken))
        {
            LogBusy(logger, wait.TotalSeconds, priority);
            return NationalSignatureResult.Unavailable;
        }

        try
        {
            return Start() is { } library && Stock(library, list) ? step(library) : NationalSignatureResult.Unavailable;
        }
        finally
        {
            _gate.Exit();
        }
    }

    /// <summary>
    /// The hash of data for an imprint: SHA-2 by .NET, the national algorithms by the library.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="oid">The hash algorithm.</param>
    /// <param name="data">The data.</param>
    /// <returns>The hash, or <see langword="null"/> for an algorithm neither knows or a failure of the library.</returns>
    private byte[]? ImprintOf(IitLibrary library, string? oid, byte[] data)
    {
        switch (oid)
        {
            case Oids.Sha256:
                return SHA256.HashData(data);
            case Oids.Sha384:
                return SHA384.HashData(data);
            case Oids.Sha512:
                return SHA512.HashData(data);
        }

        if (LibraryHash(oid) is not { } algorithm)
        {
            return null;
        }

        var error = library.Hash(algorithm, data, certificate: null, out var hash);
        if (error != IitLibrary.ErrorNone)
        {
            LogLibraryError(logger, "hash", library.Describe(error));
            return null;
        }

        return hash;
    }

    /// <summary>
    /// Verifies a detached signature with the library (inside a turn): the value and the chain from the store, offline.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="stripped">The signature carrying no certificate but the signer's.</param>
    /// <param name="document">The signed bytes.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <returns>The outcome.</returns>
    private NationalSignatureResult VerifyValue(IitLibrary library, byte[] stripped, byte[] document, X509Certificate2 signer)
    {
        // Offline always: the status is a turn of its own (StatusOfAsync).
        var error = library.Verify(document, stripped, offline: true, noCrls: true, out var verified);
        return Checked(library, error, verified, signer);
    }

    /// <summary>
    /// Verifies one signature of an ASiC container (inside a turn): it covers every data file and is valid.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="container">The container.</param>
    /// <param name="index">Which signature, as the library counts them.</param>
    /// <param name="signer">The signer's certificate.</param>
    /// <returns>The outcome.</returns>
    private NationalSignatureResult VerifyAsicSignature(IitLibrary library, byte[] container, int index, X509Certificate2 signer)
    {
        var error = library.AsicCoversAll(container, index, out var covered);
        if (error != IitLibrary.ErrorNone)
        {
            return Failed(library, error);
        }

        if (!covered)
        {
            return NationalSignatureResult.Invalid;
        }

        error = library.VerifyAsic(container, index, out var verified);
        return Checked(library, error, verified, signer);
    }

    /// <summary>
    /// Reads who signed an ASiC container, a signature a turn and once for the container.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="priority">Whose turn it is.</param>
    /// <param name="list">The trust list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="NationalSignatureResult.Verified"/> with the certificates in the library's order, else why they were not read.</returns>
    private async Task<(NationalSignatureResult Outcome, IReadOnlyList<byte[]> Certificates)> ReadSignersAsync(NationalContainer container, NationalSignaturePriority priority, TrustList list, CancellationToken cancellationToken)
    {
        if (container.Signers is { } read)
        {
            return read;
        }

        var count = 0;
        var certificates = new List<byte[]>();
        var outcome = await InTurnAsync(priority, list, library => Failed(library, library.AsicSignatures(container.Content, out count)), cancellationToken);
        for (var index = 0; outcome == NationalSignatureResult.Verified && index < count; index++)
        {
            var at = index;
            outcome = await InTurnAsync(
                priority,
                list,
                library =>
                {
                    var error = library.AsicSigner(container.Content, at, out var certificate);
                    certificates.Add(certificate);
                    return Failed(library, error);
                },
                cancellationToken);
        }

        if (outcome != NationalSignatureResult.Unavailable)
        {
            container.Signers = (outcome, certificates);
        }

        return (outcome, certificates);
    }

    /// <summary>
    /// What an error of the library means for the signature, the unforeseen ones logged.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="error">The error code.</param>
    /// <returns>The outcome (<see cref="NationalSignatureResult.Verified"/> for no error).</returns>
    private NationalSignatureResult Failed(IitLibrary library, int error)
    {
        if (error == IitLibrary.ErrorNone)
        {
            return NationalSignatureResult.Verified;
        }

        var result = ValueOutcome(error);
        if (result == NationalSignatureResult.Unavailable)
        {
            LogLibraryError(logger, "verify", library.Describe(error));
        }

        return result;
    }

    /// <summary>
    /// What a verification of the library says: its error, else whether it verified with the signer's certificate.
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="error">The error code of the verification.</param>
    /// <param name="verified">The certificate the library verified with.</param>
    /// <param name="signer">The signer's certificate as the signature carries it.</param>
    /// <returns>The outcome.</returns>
    private NationalSignatureResult Checked(IitLibrary library, int error, (string Issuer, string Serial) verified, X509Certificate2 signer)
    {
        if (error != IitLibrary.ErrorNone)
        {
            return Failed(library, error);
        }

        if (!SameSerial(verified.Serial, signer.SerialNumber))
        {
            LogOtherSigner(logger, verified.Serial, signer.SerialNumber);
            return NationalSignatureResult.Invalid;
        }

        return NationalSignatureResult.Verified;
    }

    /// <summary>
    /// The status of a verified signer's (or time-stamping authority's) certificate at its CA by OCSP, when revocation is
    /// checked: a turn of its own, so a document waiting meanwhile goes first. The only call that takes the library online
    /// (review R3-V04), and only once every server it may ask about this certificate resolves to public addresses only;
    /// it is offline again before the turn ends.
    /// </summary>
    /// <param name="priority">Whose turn it is.</param>
    /// <param name="list">The trust list.</param>
    /// <param name="certificate">The certificate (its addresses were checked to be the providers' servers).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<NationalSignatureResult> StatusOfAsync(NationalSignaturePriority priority, TrustList list, X509Certificate2 certificate, CancellationToken cancellationToken)
    {
        if (!options.Value.CheckRevocation)
        {
            return NationalSignatureResult.Verified;
        }

        // Resolved before the turn, so a slow name server never holds the library.
        List<string>? hosts;
        try
        {
            hosts = HostsAskedFor(certificate, _accessPoints.GetValue(list, l => AccessPoints(l.Providers, logger)));
        }
        catch (JsonException)
        {
            hosts = null;
        }

        if (hosts is not { Count: > 0 } || !await ResolvesToPublicAsync(hosts, host => ResolveAsync(host, cancellationToken)))
        {
            LogNotPublic(logger, certificate.SerialNumber, hosts is null ? "unreadable" : string.Join(", ", hosts));
            return NationalSignatureResult.RevocationUnknown;
        }

        return await InTurnAsync(
            priority,
            list,
            library =>
            {
                var error = Online(library, () => library.CheckByOcsp(certificate.RawData));
                if (error == IitLibrary.ErrorNone)
                {
                    return NationalSignatureResult.Verified;
                }

                LogLibraryError(logger, "ocsp", library.Describe(error));
                return error is IitLibrary.ErrorCertificateBadByOcsp or IitLibrary.ErrorCertificateInCrl
                    ? NationalSignatureResult.Revoked
                    : NationalSignatureResult.RevocationUnknown;
            },
            cancellationToken);
    }

    /// <summary>
    /// Runs a call of the library online (OCSP on, the offline mode off) and takes it offline again whatever happens; a
    /// library that cannot be taken offline again is dropped (<see cref="Start"/> gives no library until a restart), so no
    /// later verification runs online.
    /// </summary>
    /// <param name="library">The library (inside a turn).</param>
    /// <param name="call">The call.</param>
    /// <returns>Its error code, or the error of going online.</returns>
    private int Online(IitLibrary library, Func<int> call)
    {
        try
        {
            var error = library.SetOcsp(true);
            if (error == IitLibrary.ErrorNone)
            {
                error = library.SetOffline(false);
            }

            return error == IitLibrary.ErrorNone ? call() : error;
        }
        finally
        {
            var offline = library.SetOffline(true);
            var ocsp = library.SetOcsp(false);
            if (offline != IitLibrary.ErrorNone || ocsp != IitLibrary.ErrorNone)
            {
                _library = null;
                _stored = null;
                _problem = $"the library could not be taken offline again: {library.Describe(offline != IitLibrary.ErrorNone ? offline : ocsp)}";
                LogStayedOnline(logger, _problem);
            }
        }
    }

    /// <summary>
    /// Whether the library may be given an XML signature or a container of this signer: it asks the OCSP server of the
    /// signer's CA by itself, offline or not, when the signature brings no validation data. Resolved before the turn, so a
    /// slow name server never holds the library.
    /// </summary>
    /// <param name="signer">The signer's certificate (its addresses were checked to be the providers' servers).</param>
    /// <param name="list">The trust list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it may.</returns>
    private async Task<bool> MayBeAskedAsync(X509Certificate2 signer, TrustList list, CancellationToken cancellationToken)
    {
        List<string>? hosts;
        try
        {
            hosts = HostsAskedFor(signer, _accessPoints.GetValue(list, l => AccessPoints(l.Providers, logger)));
        }
        catch (JsonException)
        {
            hosts = null;
        }

        if (hosts is not null && await LeadsNowhereInsideAsync(hosts, host => ResolveAsync(host, cancellationToken)))
        {
            return true;
        }

        LogMayNotBeAsked(logger, signer.SerialNumber, hosts is null ? "unreadable" : string.Join(", ", hosts));
        return false;
    }

    /// <summary>
    /// Resolves a host within the timeout of the library's connections.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its addresses.</returns>
    private async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.Value.ProxyTimeoutSeconds, 1, 120)));
        return await Resolver(host, limit.Token);
    }

    /// <summary>
    /// Whether a signature may carry a certificate to the library: one of the trust list itself (the CA certificates a
    /// B-LT signature brings as its validation data name the central certification body's servers), else one that is no
    /// certification authority's (<see cref="ListedCertificates.MayBeCarried"/>, audit SIG-04) and whose addresses are the
    /// providers' servers.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="list">The trust list.</param>
    /// <returns>Whether it may.</returns>
    private bool MayCarry(X509Certificate2 certificate, TrustList list)
    {
        var listed = ListedCertificates.Of(list);
        return listed.Contains(certificate) || (listed.MayBeCarried(certificate) && NamesProviderServers(certificate, list));
    }

    /// <summary>
    /// Whether every address the certificate names (OCSP, the CA's certificate) is a server of a provider: the library
    /// must never be led elsewhere by a certificate.
    /// </summary>
    /// <param name="certificate">The signer's certificate.</param>
    /// <param name="list">The trust list.</param>
    /// <returns>The result.</returns>
    private bool NamesProviderServers(X509Certificate2 certificate, TrustList list)
    {
        if (certificate.Extensions[Oids.AuthorityInformationAccess] is not { } extension)
        {
            return true;
        }

        try
        {
            var access = new X509AuthorityInformationAccessExtension(extension.RawData, extension.Critical);
            return access.EnumerateOcspUris().Concat(access.EnumerateCAIssuersUris()).All(address => TrustList.HostOf(address) is { } host
                && (list.ContainsHost(host) || options.Value.IsAllowedHost(host)));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts the library once (in a turn of the gate): no dialogs, no saved settings, a store of its own, no proxy, time
    /// stamps, LDAP or CMP, offline and without OCSP (a status takes it online for its call: <see cref="Online"/>).
    /// </summary>
    /// <returns>The library, or null.</returns>
    private IitLibrary? Start()
    {
        if (_started)
        {
            return _library;
        }

        _started = true;
        var settings = options.Value;
        if (!settings.Iit.Enabled)
        {
            _problem = "Signing:Iit:Enabled is off";
            return null;
        }

        var folder = LibraryFolder();
        try
        {
            if (!File.Exists(Path.Combine(folder, IitLibrary.FileName)))
            {
                throw new FileNotFoundException($"{IitLibrary.FileName} is not in {folder}");
            }

            // Nothing of the folder is loaded unless it holds exactly the modules this version was checked with, and no
            // table the library would read back from it was computed by anyone but this process.
            var removed = IitManifest.RemoveCaches(folder);
            if (removed > 0)
            {
                LogCachesRemoved(logger, removed, folder);
            }

            var problems = IitManifest.NativeGroup is { } group ? IitManifest.Shipped.Compare(group, folder) : ["no checked modules for this platform"];
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"the modules in {folder} are not the checked release ({string.Join("; ", problems)})");
            }

            var library = IitLibrary.Load(folder);
            Directory.CreateDirectory(OwnFolder());
            Require(library, library.SetSettingsFile(Path.Combine(OwnFolder(), "settings.ini")), "set the settings file");
            Require(library, library.Initialize(), "initialize");
            library.DisableUi();
            Require(library, library.SetRuntimeParameter("SaveSettings", 0), "turn saving the settings off");
            Require(library, library.SetRuntimeParameter("UIMode", 0), "turn the dialogs off");
            Require(library, library.SetRuntimeParameter("ConnectionsTimeout", Math.Clamp(settings.ProxyTimeoutSeconds, 1, 120) * 1000), "set the timeout");
            Require(library, library.DisableServices(), "turn the services off");
            Require(library, library.SetOffline(true), "set the mode");
            Require(library, library.SetOcsp(false), "set OCSP");
            _library = library;
            LogStarted(logger, folder);
            return library;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or PlatformNotSupportedException or InvalidOperationException)
        {
            _problem = exception.Message + LibraryPathHint(folder);
            LogStartFailed(logger, _problem);
            return null;
        }
    }

    /// <summary>
    /// Puts the CA certificates and OCSP access points of a trust list into the library (in a turn of the gate), in a new empty
    /// store folder of this process, so a CA that left the list is never trusted again; then removes the former folders
    /// of this process and those of processes that ended (another process — the operator's <c>check</c> next to the
    /// running app — keeps its own).
    /// </summary>
    /// <param name="library">The library.</param>
    /// <param name="list">The trust list.</param>
    /// <returns>Whether the store holds the list.</returns>
    private bool Stock(IitLibrary library, TrustList list)
    {
        if (ReferenceEquals(_stored, list))
        {
            return true;
        }

        var root = Folder(options.Value.Iit.StorePath);
        var own = OwnFolder();
        var folder = Path.Combine(own, $"{list.CertificatesETag.Trim('"')[..16]}-{Path.GetRandomFileName()}");
        try
        {
            Directory.CreateDirectory(folder);

            // No revocation lists: the store holds only the CA certificates of the list, and the status of a certificate
            // comes from the OCSP server of its CA when Signing:CheckRevocation is on (StatusOfAsync: anything but a good
            // answer refuses the signature), never from a list the library would have to download or keep.
            Require(library, library.SetFileStore(folder, checkCrls: false, autoDownloadCrls: false, saveLoadedCertificates: false), "set the store");
            Require(library, library.SaveCertificates(list.Certificates), "save the CA certificates");
            foreach (var (issuer, address, port) in _accessPoints.GetValue(list, l => AccessPoints(l.Providers, logger)))
            {
                Require(library, library.SetOcspAccessPoint(issuer, address, port), "set an OCSP access point");
            }

            _stored = list;
            Sweep(Directory.EnumerateDirectories(own).Where(f => f != folder));
            Sweep(Directory.EnumerateDirectories(root, "p*").Where(f => f != own && !Running(Path.GetFileName(f))));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            _problem = exception.Message;
            LogLibraryError(logger, "stock the store", exception.Message);
            return false;
        }
    }

    /// <summary>
    /// The folder of the library's modules: the configured one, else the modules shipped with the app.
    /// </summary>
    /// <returns>The folder.</returns>
    private string LibraryFolder() => string.IsNullOrWhiteSpace(options.Value.Iit.LibraryPath)
        ? Path.Combine(AppContext.BaseDirectory, "iit")
        : Folder(options.Value.Iit.LibraryPath);

    /// <summary>
    /// The store folder of this process (its settings file and its certificate stores).
    /// </summary>
    /// <returns>The folder.</returns>
    private string OwnFolder() => Path.Combine(Folder(options.Value.Iit.StorePath), $"p{Environment.ProcessId}");

    /// <summary>
    /// A folder of the settings as an absolute path.
    /// </summary>
    /// <param name="path">The configured path.</param>
    /// <returns>The folder.</returns>
    private string Folder(string path) => Path.GetFullPath(path, environment.ContentRootPath);
}
