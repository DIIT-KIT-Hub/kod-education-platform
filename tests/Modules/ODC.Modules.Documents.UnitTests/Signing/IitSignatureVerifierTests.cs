using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The server's verification of the national algorithms through the vendor's IIT library (the modules shipped in
/// <c>src/ODC.Web/Native/iit</c>): the library starts with the CA certificates of the trust list in a store of its own,
/// a certificate that is not issued by a listed CA or names servers outside the providers never reaches it, and one
/// that only imitates a listed CA is refused by it. A real signature of the national algorithms needs a qualified key:
/// that one is checked with a real key (the README of the modules).
/// </summary>
[Collection(IitLibraryCollection.Name)]
public sealed class IitSignatureVerifierTests : IDisposable
{
    /// <summary>
    /// The document every test signs.
    /// </summary>
    private static readonly byte[] Document = Encoding.UTF8.GetBytes("Наказ № 1 про організацію документообігу");

    /// <summary>
    /// The content root (the trust list copy, the library's store).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The certification authority of the tests (not on the trust list).
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="IitSignatureVerifierTests"/> class with the bundled trust list.
    /// </summary>
    public IitSignatureVerifierTests()
    {
        var bundled = Directory.CreateDirectory(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign", "data")).FullName;
        File.Copy(Bundled("CAs.json"), Path.Combine(bundled, "CAs.json"));
        File.Copy(Bundled("CACertificates.p7b"), Path.Combine(bundled, "CACertificates.p7b"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task The_library_starts_with_the_trust_list_and_refuses_a_certificate_that_only_imitates_a_listed_authority()
    {
        var verifier = Verifier(new IitOptions());

        var (configured, ready, detail) = await verifier.StateAsync(TestContext.Current.CancellationToken);
        Assert.True(ready, detail);
        Assert.True(configured);
        Assert.Contains("CA certificates in the store", detail, StringComparison.Ordinal);
        Assert.Equal(new NationalSignatureState(true, detail), await verifier.DescribeAsync(TestContext.Current.CancellationToken));

        using var imitation = Imitation(ProviderHost());
        var refused = await verifier.VerifyAsync(Sign(imitation), Document, imitation, NationalSignaturePriority.High, TestContext.Current.CancellationToken);
        Assert.True(refused is NationalSignatureResult.Invalid or NationalSignatureResult.Untrusted, $"{refused}");
        Assert.Equal(NationalSignatureResult.Invalid, await verifier.VerifyAsync([1, 2, 3], Document, imitation, NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // What is no container or no XML signature: the library reads no signer and verifies nothing.
        // Who signed a container is asked once, however many of its signatures are verified (review R3-E02).
        var container = new NationalContainer([1, 2, 3]);
        var notAContainer = await verifier.VerifyAsicAsync(container, imitation, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken);
        Assert.True(notAContainer is NationalSignatureResult.Invalid or NationalSignatureResult.Untrusted, $"{notAContainer}");
        Assert.Equal(notAContainer, container.Signers?.Outcome);
        Assert.Equal(notAContainer, await verifier.VerifyAsicAsync(container, imitation, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Null(await verifier.XmlSignerAsync(Encoding.UTF8.GetBytes("<document/>"), 0, NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // The store is filled once per trust list, in one folder of this process.
        Assert.True((await verifier.StateAsync(TestContext.Current.CancellationToken)).Ready);
        Assert.Single(Directory.GetDirectories(Path.Combine(_folder.Path, "iit", $"p{System.Environment.ProcessId}")));
    }

    [Fact]
    public async Task A_certificate_of_another_authority_or_naming_other_servers_never_reaches_the_library()
    {
        var verifier = Verifier(new IitOptions { Enabled = false });
        using var stranger = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1));
        using var elsewhere = Imitation("ocsp.example.org");
        using var listed = Imitation(ProviderHost());

        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsync(Sign(stranger), Document, stranger, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsync(Sign(elsewhere), Document, elsewhere, NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // The same for a container and an XML signature, and for a certificate they carry that names other servers.
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsicAsync(new NationalContainer([1, 2, 3]), stranger, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsicAsync(new NationalContainer([1, 2, 3]), elsewhere, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsicAsync(new NationalContainer([1, 2, 3]), listed, [elsewhere], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyXmlAsync([1, 2, 3], 0, [], stranger, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyXmlAsync([1, 2, 3], 0, [], listed, [elsewhere], NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // One whose SHA-2 signature the server itself can check, and it is not the listed authority's (audit SIG-04).
        using var checkable = Imitation(ProviderHost(), national: false);
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyAsync(Sign(checkable), Document, checkable, NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // A certificate the library would be asked about, with the library turned off.
        Assert.Equal(NationalSignatureResult.Unavailable, await verifier.VerifyAsync(Sign(listed), Document, listed, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Unavailable, await verifier.VerifyAsicAsync(new NationalContainer([1, 2, 3]), listed, [listed], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Unavailable, await verifier.VerifyXmlAsync([1, 2, 3], 0, [], listed, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Null(await verifier.XmlSignerAsync([1, 2, 3], 0, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Null(await verifier.HashAsync(Oids.Gost34311, [1, 2, 3], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(new NationalSignatureState(false, "Signing:Iit:Enabled is off"), await verifier.DescribeAsync(TestContext.Current.CancellationToken));
        Assert.Equal((false, false, "Signing:Iit:Enabled is off"), await verifier.StateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_container_or_an_xml_signature_whose_provider_leads_inside_never_reaches_the_library_r3_e04()
    {
        // The library asks the OCSP server about them by itself, offline or not: given to it, these would be told as invalid.
        using var listed = Imitation(ProviderHost());
        var asked = new List<string>();
        var inside = Verifier(new IitOptions(), (host, _) =>
        {
            asked.Add(host);
            return Task.FromResult<IPAddress[]>([IPAddress.Parse("10.0.0.5")]);
        });

        Assert.Equal(NationalSignatureResult.Unavailable, await inside.VerifyAsicAsync(new NationalContainer([1, 2, 3]), listed, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));

        // The first address inside decides, whichever of the provider's servers it is.
        Assert.NotEmpty(asked);
        asked.Clear();
        Assert.Equal(NationalSignatureResult.Unavailable, await inside.VerifyXmlAsync([1, 2, 3], 0, [], listed, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.NotEmpty(asked);

        // The same at a public address reaches the library, which finds no signature there.
        var outside = Verifier(new IitOptions(), static (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse("8.8.8.8")]));
        var read = await outside.VerifyAsicAsync(new NationalContainer([1, 2, 3]), listed, [], NationalSignaturePriority.High, TestContext.Current.CancellationToken);
        Assert.True(read is NationalSignatureResult.Invalid or NationalSignatureResult.Untrusted, $"{read}");
    }

    [Fact]
    public async Task A_time_stamp_of_an_authority_the_trust_list_does_not_name_never_reaches_the_library()
    {
        var verifier = Verifier(new IitOptions { Enabled = false });
        using var service = TimeStamping();
        using var signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1));

        Assert.Equal(NationalSignatureResult.Invalid, await verifier.VerifyTimeStampAsync([1, 2, 3], Document, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyTimeStampAsync(Token(Document, service), Document, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
        Assert.Equal(NationalSignatureResult.Untrusted, await verifier.VerifyTimeStampAsync(Token(Document, signer), Document, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_time_stamp_token_is_given_to_the_library_as_a_detached_signature_of_its_content()
    {
        using var service = TimeStamping();
        var token = Token(Document, service);

        Assert.False(TimeStampTokens.IsNational(token));
        Assert.Null(TimeStampTokens.IsNational([1, 2, 3]));
        Assert.Null(TimeStampTokens.IsNational(Sign(service)));
        Assert.True(TimeStampTokens.IsTimeStamping(service));
        Assert.False(TimeStampTokens.IsTimeStamping(_authority.Root));

        // The content is the TSTInfo, the token without it still verifies over it, with the authority's certificate only
        // (also when the token does not carry it and the trust list does).
        var (detached, content, authority) = TimeStampTokens.Detach(token, [])!.Value;
        Assert.True(Rfc3161TimestampTokenInfo.TryDecode(content, out var info, out _));
        Assert.Equal(SHA256.HashData(Document), info.GetMessageHash().ToArray());
        Assert.Equal(service.Thumbprint, authority.Thumbprint);
        var check = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), content), detached: true);
        check.Decode(detached);
        check.CheckSignature(verifySignatureOnly: true);
        Assert.Equal([service.Thumbprint], check.Certificates.Select(static c => c.Thumbprint));

        var bare = Token(Document, service, X509IncludeOption.None);
        Assert.Null(TimeStampTokens.Detach(bare, []));
        Assert.Equal(service.Thumbprint, TimeStampTokens.Detach(bare, [_authority.Root, service])!.Value.Authority.Thumbprint);
        Assert.Null(TimeStampTokens.Detach([1, 2, 3], []));
    }

    [Theory]
    [InlineData(Oids.Gost34311, 32)]
    [InlineData(Oids.Kupyna256, 32)]
    [InlineData(Oids.Kupyna384, 48)]
    [InlineData(Oids.Kupyna512, 64)]
    public async Task The_library_computes_the_national_digests(string algorithm, int length)
    {
        // Review R3-C03: the digest of a certificate in the signed attributes is compared with one the library computes.
        var verifier = Verifier(new IitOptions());

        var digest = await verifier.HashAsync(algorithm, _authority.Root.RawData, NationalSignaturePriority.High, TestContext.Current.CancellationToken);
        var other = await verifier.HashAsync(algorithm, Document, NationalSignaturePriority.High, TestContext.Current.CancellationToken);

        Assert.Equal(length, digest?.Length);
        Assert.NotEqual(digest, other);
        Assert.Null(await verifier.HashAsync("1.2.3.4", Document, NationalSignaturePriority.High, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Without_the_modules_of_the_library_nothing_starts()
    {
        var (_, ready, detail) = await Verifier(new IitOptions { LibraryPath = "missing" }).StateAsync(TestContext.Current.CancellationToken);

        Assert.False(ready);
        Assert.Contains($"{IitLibrary.FileName} is not in", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cache_found_beside_the_modules_is_removed_before_the_library_is_loaded()
    {
        // The shipped modules, as every test loads them (one copy of the native library per process).
        var planted = Path.Combine(AppContext.BaseDirectory, "iit", "DSTU4145CacheN2.cap");
        File.WriteAllText(planted, "tables nobody checked");

        var (_, ready, detail) = await Verifier(new IitOptions()).StateAsync(TestContext.Current.CancellationToken);

        Assert.True(ready, detail);
        Assert.False(File.Exists(planted) && File.ReadAllText(planted) == "tables nobody checked", "the planted cache is still there");
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("added")]
    [InlineData("missing")]
    public async Task Modules_that_are_not_the_checked_release_are_never_loaded(string tampering)
    {
        // Every file is written once, as the test needs it, and never opened for writing or deleted again (review R7-A04):
        // a file just written may still be read by someone else — on Windows a virus scanner opens a new DLL at once —,
        // and a second write or the deletion then fails with a sharing violation. What the library writes into its
        // folder is left out: the other tests' library may be writing it now.
        var modules = Directory.CreateDirectory(Path.Combine(_folder.Path, "modules")).FullName;
        var group = IitManifest.NativeGroup;
        Assert.NotNull(group);
        var shipped = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "iit"))
            .Where(f => !IitManifest.IsWrittenByLibrary(group, Path.GetFileName(f)))
            .ToList();
        var extension = OperatingSystem.IsWindows() ? ".dll" : ".so";
        var other = shipped.Select(Path.GetFileName).First(f => f != IitLibrary.FileName && f!.EndsWith(extension, StringComparison.Ordinal))!;
        foreach (var file in shipped)
        {
            var name = Path.GetFileName(file);
            if (name != other || tampering == "added")
            {
                File.Copy(file, Path.Combine(modules, name));
            }
            else if (tampering == "changed")
            {
                var bytes = File.ReadAllBytes(file);
                bytes[^1] ^= 0x01;
                File.WriteAllBytes(Path.Combine(modules, name), bytes);
            }
        }

        var named = other;
        if (tampering == "added")
        {
            named = "extra" + extension;
            File.WriteAllBytes(Path.Combine(modules, named), [0x7F, 0x45, 0x4C, 0x46]);
        }

        var (_, ready, detail) = await Verifier(new IitOptions { LibraryPath = modules }).StateAsync(TestContext.Current.CancellationToken);

        Assert.False(ready);
        Assert.Contains("not the checked release", detail, StringComparison.Ordinal);
        Assert.Contains(named, detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_modules_are_the_checked_release()
    {
        var group = IitManifest.NativeGroup;
        Assert.NotNull(group);

        Assert.Empty(IitManifest.Shipped.Compare(group, Path.Combine(AppContext.BaseDirectory, "iit")));
    }

    [Theory]
    [InlineData(IitLibrary.ErrorBadSignature, nameof(NationalSignatureResult.Invalid))]
    [InlineData(IitLibrary.ErrorMalformed, nameof(NationalSignatureResult.Invalid))]
    [InlineData(IitLibrary.ErrorBadCertificate, nameof(NationalSignatureResult.Untrusted))]
    [InlineData(IitLibrary.ErrorCertificateNotFound, nameof(NationalSignatureResult.Untrusted))]
    [InlineData(IitLibrary.ErrorInvalidCertificateTime, nameof(NationalSignatureResult.Untrusted))]
    [InlineData(IitLibrary.ErrorCertificateInCrl, nameof(NationalSignatureResult.Revoked))]
    [InlineData(IitLibrary.ErrorCertificateBadByOcsp, nameof(NationalSignatureResult.Revoked))]
    [InlineData(0x0051, nameof(NationalSignatureResult.RevocationUnknown))]
    [InlineData(0x000D, nameof(NationalSignatureResult.RevocationUnknown))]
    [InlineData(0x0001, nameof(NationalSignatureResult.Unavailable))]
    public void Each_error_of_the_library_has_its_meaning(int error, string meaning)
        => Assert.Equal(meaning, IitSignatureVerifier.Outcome(error).ToString());

    [Theory]
    [InlineData(0x0037)]
    [InlineData(0x0051)]
    [InlineData(0x0054)]
    [InlineData(0x0005)]
    [InlineData(0x000D)]
    public void An_error_about_the_status_while_the_value_is_checked_verifies_nothing(int error)
    {
        // The value was not compared then: an import that read "status unknown" took other bytes for the signed ones.
        Assert.Equal(NationalSignatureResult.Unavailable, IitSignatureVerifier.ValueOutcome(error));
        Assert.Equal(NationalSignatureResult.Invalid, IitSignatureVerifier.ValueOutcome(IitLibrary.ErrorBadSignature));
        Assert.Equal(NationalSignatureResult.Revoked, IitSignatureVerifier.ValueOutcome(IitLibrary.ErrorCertificateInCrl));
    }

    [Theory]
    [InlineData("00 1A 2B", "1a2b", true)]
    [InlineData("1A2B", "001A2B", true)]
    [InlineData("1A2B", "1A2C", false)]
    [InlineData("", "", false)]
    public void Serial_numbers_are_compared_as_numbers(string library, string certificate, bool same)
        => Assert.Equal(same, IitSignatureVerifier.SameSerial(library, certificate));

    [Fact]
    public void Only_the_signers_certificate_stays_in_the_signature_given_to_the_library()
    {
        using var signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1));
        var cms = new SignedCms(new ContentInfo(Document), detached: true);
        cms.ComputeSignature(new CmsSigner(signer) { IncludeOption = X509IncludeOption.EndCertOnly });
        cms.AddCertificate(_authority.Root);

        var stripped = new SignedCms();
        stripped.Decode(IitSignatureVerifier.OnlySigner(cms.Encode(), signer)!);

        Assert.Equal([signer.Thumbprint], stripped.Certificates.Select(static c => c.Thumbprint));
        Assert.Null(IitSignatureVerifier.OnlySigner([1, 2, 3], signer));
    }

    [Theory]
    [InlineData("ca.tax.gov.ua/services/ocsp/", "80", "80")]
    [InlineData("ca.treasury.gov.ua", "43222", "43222")]
    [InlineData("ca.gp.gov.ua/ocsp", "", "80")]
    [InlineData("ca.gp.gov.ua/ocsp", null, "80")]
    [InlineData("ca.gp.gov.ua/ocsp", "0080", "80")]
    [InlineData("http://ca.tax.gov.ua/services/ocsp/", "80", null)]
    [InlineData("user@ca.tax.gov.ua/ocsp", "80", null)]
    [InlineData("ca.tax.gov.ua:8080/ocsp", "80", null)]
    [InlineData("ca.tax.gov.ua/ocsp?next=10.0.0.1", "80", null)]
    [InlineData("ca.tax.gov.ua/ocsp#x", "80", null)]
    [InlineData("ca.tax.gov.ua\\10.0.0.1", "80", null)]
    [InlineData("ca.tax.gov.ua/oc sp", "80", null)]
    [InlineData(" ca.tax.gov.ua/ocsp", "80", null)]
    [InlineData("10.0.0.1/ocsp", "80", null)]
    [InlineData("localhost/ocsp", "80", null)]
    [InlineData("ca.tax.gov.ua/ocsp", "0", null)]
    [InlineData("ca.tax.gov.ua/ocsp", "65536", null)]
    [InlineData("ca.tax.gov.ua/ocsp", "80;", null)]
    [InlineData("ca.tax.gov.ua/ocsp", "-1", null)]
    public void The_library_is_given_only_plain_access_points(string? address, string? port, string? given)
    {
        // Review R3-V04: a host name with a dot, a path of plain characters and a port number; nothing a URL parser
        // could read another host or port from.
        var point = IitSignatureVerifier.AccessPoint(address, port);

        Assert.Equal(given, point?.Port);
        if (given is not null)
        {
            Assert.Equal(address, point!.Value.Address);
        }
    }

    [Fact]
    public void Every_access_point_of_the_shipped_trust_list_is_plain()
    {
        using var providers = JsonDocument.Parse(File.ReadAllBytes(Bundled("CAs.json")));
        var points = providers.RootElement.EnumerateArray()
            .Where(static p => p.TryGetProperty("ocspAccessPointAddress", out var a) && !string.IsNullOrEmpty(a.GetString()))
            .Select(static p => (Address: p.GetProperty("ocspAccessPointAddress").GetString(), Port: p.TryGetProperty("ocspAccessPointPort", out var port) ? port.GetString() : null))
            .ToList();

        Assert.NotEmpty(points);
        Assert.All(points, point => Assert.NotNull(IitSignatureVerifier.AccessPoint(point.Address, point.Port)));
    }

    [Fact]
    public void The_status_is_asked_of_the_access_point_of_the_issuer_and_the_servers_the_certificate_names()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=КНЕДП Тест", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension(["http://ocsp.example.ua/services/ocsp/"], ["http://ca.example.ua/certificates/ca.cer"]));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        (string, string, string)[] points = [("КНЕДП Тест", "ca.example.ua/services/ocsp/", "80"), ("Інший КНЕДП", "other.example.ua/ocsp", "80")];

        var hosts = IitSignatureVerifier.HostsAskedFor(certificate, points);

        Assert.Equal(["ca.example.ua", "ocsp.example.ua"], hosts!.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_library_goes_online_only_when_every_server_resolves_to_public_addresses_only()
    {
        // Review R3-V04: the library connects by itself to whichever address it picks, so one internal address among the
        // public ones, a name that does not resolve or answers nothing in time keeps it offline.
        var public1 = IPAddress.Parse("193.0.0.1");
        var public2 = IPAddress.Parse("2a00:1450::1");
        Dictionary<string, IPAddress[]> names = new(StringComparer.Ordinal)
        {
            ["ca.example.ua"] = [public1, public2],
            ["mixed.example.ua"] = [public1, IPAddress.Parse("10.0.0.5")],
            ["loopback.example.ua"] = [IPAddress.Loopback],
            ["mapped.example.ua"] = [IPAddress.Parse("::ffff:192.168.1.1")],
            ["none.example.ua"] = [],
        };
        Task<IPAddress[]> Resolve(string host) => host switch
        {
            "missing.example.ua" => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound)),
            "slow.example.ua" => Task.FromException<IPAddress[]>(new OperationCanceledException()),
            _ => Task.FromResult(names[host]),
        };

        Assert.True(await IitSignatureVerifier.ResolvesToPublicAsync(["ca.example.ua"], Resolve));
        Assert.True(await IitSignatureVerifier.ResolvesToPublicAsync([], Resolve));
        foreach (var host in new[] { "mixed.example.ua", "loopback.example.ua", "mapped.example.ua", "none.example.ua", "missing.example.ua", "slow.example.ua" })
        {
            Assert.False(await IitSignatureVerifier.ResolvesToPublicAsync(["ca.example.ua", host], Resolve), host);
        }

        // An XML signature makes the library ask by itself, offline or not: it is given none that would lead it inside, and a
        // name nobody has leads nowhere (a provider that is gone, whose signatures bring their own validation data).
        Assert.True(await IitSignatureVerifier.LeadsNowhereInsideAsync(["ca.example.ua", "none.example.ua", "missing.example.ua"], Resolve));
        foreach (var host in new[] { "mixed.example.ua", "loopback.example.ua", "mapped.example.ua", "slow.example.ua" })
        {
            Assert.False(await IitSignatureVerifier.LeadsNowhereInsideAsync(["ca.example.ua", host], Resolve), host);
        }
    }

    /// <summary>
    /// The path of a file of the bundled trust list copied next to the tests.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path.</returns>
    private static string Bundled(string name) => Path.Combine(AppContext.BaseDirectory, "TrustList", name);

    /// <summary>
    /// The host of the OCSP server of the first provider of the bundled list.
    /// </summary>
    /// <returns>The host.</returns>
    private static string ProviderHost()
    {
        using var providers = JsonDocument.Parse(File.ReadAllBytes(Bundled("CAs.json")));
        var address = providers.RootElement.EnumerateArray().Select(static p => p.TryGetProperty("ocspAccessPointAddress", out var a) ? a.GetString() : null).First(static a => !string.IsNullOrEmpty(a))!;
        return address.Split('/')[0];
    }

    /// <summary>
    /// A CA certificate of the bundled list that names its key.
    /// </summary>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 ListedAuthority()
    {
        var bundle = new SignedCms();
        bundle.Decode(File.ReadAllBytes(Bundled("CACertificates.p7b")));
        return bundle.Certificates.First(static c => c.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Any());
    }

    /// <summary>
    /// A certificate of the signer that names a listed CA as its issuer (its name and key identifier) and an OCSP server,
    /// but is signed by a key of its own.
    /// </summary>
    /// <param name="ocspHost">The host of the OCSP server it names.</param>
    /// <param name="national">Whether it claims a signature of the national algorithms, which only the library can check.</param>
    /// <returns>The certificate with its private key.</returns>
    private static X509Certificate2 Imitation(string ocspHost, bool national = true)
    {
        var authority = ListedAuthority();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(TestAuthority.Person("Шевченко", "Тарас Григорович"), key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromSubjectKeyIdentifier(authority.Extensions.OfType<X509SubjectKeyIdentifierExtension>().First()));
        request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension([$"http://{ocspHost}/services/ocsp/"], null));
        using var issued = request.Create(authority.SubjectName, national ? new NationalGenerator(key) : X509SignatureGenerator.CreateForECDsa(key), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1), [1, 2, 3, 4]);
        return issued.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// A detached CMS signature of the document.
    /// </summary>
    /// <param name="certificate">The signer's certificate with its key.</param>
    /// <returns>The signature.</returns>
    private static byte[] Sign(X509Certificate2 certificate)
    {
        var cms = new SignedCms(new ContentInfo(Document), detached: true);
        cms.ComputeSignature(new CmsSigner(certificate) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly });
        return cms.Encode();
    }

    /// <summary>
    /// An RFC 3161 time-stamp token of bytes (SHA-256).
    /// </summary>
    /// <param name="data">The bytes it covers.</param>
    /// <param name="service">The certificate of the service with its key.</param>
    /// <param name="include">The certificates the token carries.</param>
    /// <returns>The token.</returns>
    private static byte[] Token(byte[] data, X509Certificate2 service, X509IncludeOption include = X509IncludeOption.EndCertOnly)
    {
        var info = new Rfc3161TimestampTokenInfo(new Oid("1.2.3.4"), new Oid("2.16.840.1.101.3.4.2.1"), SHA256.HashData(data), new byte[] { 1, 2, 3 }, DateTimeOffset.UtcNow);
        var token = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        token.ComputeSignature(new CmsSigner(service) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = include });
        return token.Encode();
    }

    /// <summary>
    /// A certificate of a time-stamping service of the test authority.
    /// </summary>
    /// <returns>The certificate with its private key.</returns>
    private X509Certificate2 TimeStamping() => _authority.Issue(
        new X500DistinguishedName("CN=Служба позначок часу"),
        DateTimeOffset.UtcNow.AddYears(-1),
        DateTimeOffset.UtcNow.AddYears(1),
        usage: X509KeyUsageFlags.DigitalSignature,
        qualified: false,
        extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.8") }, critical: true)]);

    /// <summary>
    /// A verifier on the test folder with the bundled trust list, no revocation check and no download.
    /// </summary>
    /// <param name="iit">The settings of the library.</param>
    /// <param name="resolver">Looks up the addresses of a host (the system by default).</param>
    /// <returns>The verifier.</returns>
    private IitSignatureVerifier Verifier(IitOptions iit, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
    {
        iit.StorePath = "iit";
        var options = Options.Create(new SigningOptions { CheckRevocation = false, Iit = iit, TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.Zero } });
        var environment = new WebEnvironment(_folder.Path);
        return new IitSignatureVerifier(new TrustListStore(environment, options, new RecordingLogger<TrustListStore>()), options, environment, new RecordingLogger<IitSignatureVerifier>())
        {
            Resolver = resolver ?? Dns.GetHostAddressesAsync,
        };
    }

    /// <summary>
    /// Signs a certificate with an ECDSA key under the name of the national algorithm (ДСТУ 4145), so the server cannot tell
    /// by itself that nobody of the trust list signed it.
    /// </summary>
    /// <param name="key">The key.</param>
    private sealed class NationalGenerator(ECDsa key) : X509SignatureGenerator
    {
        /// <inheritdoc />
        public override byte[] GetSignatureAlgorithmIdentifier(HashAlgorithmName hashAlgorithm)
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.804.2.1.1.1.1.3.1.1");
            }

            return writer.Encode();
        }

        /// <inheritdoc />
        public override byte[] SignData(byte[] data, HashAlgorithmName hashAlgorithm) => key.SignData(data, HashAlgorithmName.SHA256);

        /// <inheritdoc />
        protected override PublicKey BuildPublicKey() => new(key);
    }
}
