using System.Net;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The state of a signer's certificate is asked for afresh (audit SIG-05): .NET on Linux took a revocation list it had
/// kept before asking OCSP, so a certificate revoked since the list signed for days.
/// </summary>
public sealed class CertificateStatusTests : IDisposable
{
    /// <summary>
    /// The OCSP server the certificate names.
    /// </summary>
    private const string Ocsp = "http://ocsp.example.ua/services/ocsp/";

    /// <summary>
    /// The revocation list the certificate names.
    /// </summary>
    private const string Crl = "http://ca.example.ua/list.crl";

    /// <summary>
    /// The moment of the checks.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The servers.
    /// </summary>
    private readonly Servers _servers = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _servers.Dispose();
        _authority.Dispose();
    }

    [Fact]
    public async Task A_certificate_ocsp_knows_as_revoked_is_revoked_whatever_an_older_list_says()
    {
        using var certificate = Certificate(Ocsp, Crl);
        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddDays(-2), Now.AddDays(5));
        _servers.Answers[Ocsp] = request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now, revoked: true, StatusFixture.NonceOf(request)));

        Assert.Equal(CertificateTrustResult.Revoked, await CheckAsync(certificate));
        Assert.Equal([Ocsp], _servers.Asked);
    }

    [Fact]
    public async Task A_fresh_answer_about_a_good_certificate_is_trusted_and_asked_for_every_signature()
    {
        using var certificate = Certificate(Ocsp, Crl);
        _servers.Answers[Ocsp] = request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now, nonce: StatusFixture.NonceOf(request)));

        Assert.Equal(CertificateTrustResult.Trusted, await CheckAsync(certificate));
        Assert.Equal(CertificateTrustResult.Trusted, await CheckAsync(certificate));
        Assert.Equal([Ocsp, Ocsp], _servers.Asked);
    }

    [Fact]
    public async Task An_answer_that_is_old_foreign_or_of_another_request_tells_nothing()
    {
        using var certificate = Certificate(Ocsp, Crl);
        using var other = Certificate(Ocsp, Crl);
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var impostor = _authority.Impostor();

        // A list that would vouch for the certificate: it is not asked while the certificate names an OCSP server.
        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddHours(-1), Now.AddDays(5));
        Func<byte[], byte[]>[] answers =
        [
            _ => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now, nonce: [1, 2, 3])),
            _ => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now.AddHours(-2))),
            request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now.AddHours(-25), nonce: StatusFixture.NonceOf(request))),
            request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now.AddHours(1), nonce: StatusFixture.NonceOf(request))),
            request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, other, Now, nonce: StatusFixture.NonceOf(request))),
            request => StatusFixture.Response(StatusFixture.Basic(stranger, _authority.Root, certificate, Now, nonce: StatusFixture.NonceOf(request))),
            request => StatusFixture.Response(StatusFixture.Basic(impostor, _authority.Root, certificate, Now, nonce: StatusFixture.NonceOf(request))),
            _ => [0x30, 0x03, 0x0A, 0x01, 0x03],
            _ => [1, 2, 3],
        ];
        foreach (var answer in answers)
        {
            _servers.Answers[Ocsp] = answer;
            Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(certificate));
        }

        // Nobody answers at all.
        _servers.Answers.Remove(Ocsp);
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(certificate));
        Assert.DoesNotContain(Crl, _servers.Asked);

        // An answer without a nonce is taken when it is of the last hour.
        _servers.Answers[Ocsp] = _ => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, Now.AddMinutes(-30)));
        Assert.Equal(CertificateTrustResult.Trusted, await CheckAsync(certificate));
    }

    [Fact]
    public async Task Without_an_ocsp_server_a_list_of_the_last_day_decides()
    {
        using var certificate = Certificate(ocsp: null, Crl);
        using var stranger = new TestAuthority();

        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddHours(-20), Now.AddDays(5));
        Assert.Equal(CertificateTrustResult.Trusted, await CheckAsync(certificate));

        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddHours(-20), Now.AddDays(5), certificate);
        Assert.Equal(CertificateTrustResult.Revoked, await CheckAsync(certificate));

        // A list of last week, one no longer in force, one another key signed.
        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddDays(-6), Now.AddDays(1));
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(certificate));
        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddHours(-20), Now.AddHours(-1));
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(certificate));
        _servers.Answers[Crl] = _ => StatusFixture.List(stranger, Now.AddHours(-1), Now.AddDays(5));
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(certificate));

        // A certificate that names no server at all.
        using var silent = Certificate(ocsp: null, crl: null);
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await CheckAsync(silent));
    }

    [Fact]
    public async Task The_good_state_of_a_listed_certificate_is_remembered_for_an_hour_r3_c06()
    {
        // A time-stamping service stands in the trust list itself: while the server of its authority is silent, people go on
        // signing with its stamps. The certificate names a list too, which decides nothing while there is an OCSP server.
        using var service = Certificate(Ocsp, Crl);
        var clock = new DocumentWorld.ManualClock(Now);
        var status = new CertificateStatus(_servers, clock, new RecordingLogger<CertificateStatus>());
        var listed = new ListedCertificates([_authority.Root, service]);
        void Answer(X509Certificate2 certificate, bool revoked) => _servers.Answers[Ocsp]
            = request => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, clock.Now, revoked, StatusFixture.NonceOf(request)));
        Task<CertificateTrustResult> Check(X509Certificate2 certificate) => status.CheckAsync([certificate, _authority.Root], listed, TestContext.Current.CancellationToken);

        _servers.Answers[Crl] = _ => StatusFixture.List(_authority, Now.AddHours(-1), Now.AddDays(5));
        Answer(service, revoked: false);
        Assert.Equal(CertificateTrustResult.Trusted, await Check(service));
        _servers.Answers.Remove(Ocsp);
        clock.Now = Now + CertificateStatus.ListedKept - TimeSpan.FromMinutes(1);
        Assert.Equal(CertificateTrustResult.Trusted, await Check(service));
        Assert.Equal([Ocsp], _servers.Asked);

        // After the hour it is asked about again; silence is not remembered, nor is a revocation.
        clock.Now = Now + CertificateStatus.ListedKept;
        Assert.Equal(CertificateTrustResult.RevocationUnknown, await Check(service));
        Answer(service, revoked: true);
        Assert.Equal(CertificateTrustResult.Revoked, await Check(service));
        Answer(service, revoked: false);
        Assert.Equal(CertificateTrustResult.Trusted, await Check(service));
        Assert.Equal([Ocsp, Ocsp, Ocsp, Ocsp], _servers.Asked);

        // A person's certificate, which the list does not hold, is asked about every time.
        using var person = Certificate(Ocsp, Crl);
        Answer(person, revoked: false);
        Assert.Equal(CertificateTrustResult.Trusted, await Check(person));
        Answer(person, revoked: true);
        Assert.Equal(CertificateTrustResult.Revoked, await Check(person));
        Assert.DoesNotContain(Crl, _servers.Asked);
    }

    /// <summary>
    /// A certificate of a person that names the servers of its state.
    /// </summary>
    /// <param name="ocsp">The OCSP server, or <see langword="null"/>.</param>
    /// <param name="crl">The revocation list, or <see langword="null"/>.</param>
    /// <returns>The certificate.</returns>
    private X509Certificate2 Certificate(string? ocsp, string? crl)
    {
        List<X509Extension> extensions = [];
        if (ocsp is not null)
        {
            extensions.Add(new X509AuthorityInformationAccessExtension([ocsp], null));
        }

        if (crl is not null)
        {
            extensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([crl]));
        }

        return _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), Now.AddYears(-1), Now.AddYears(1), extensions: [.. extensions]);
    }

    /// <summary>
    /// Checks a certificate of the authority.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The outcome.</returns>
    private Task<CertificateTrustResult> CheckAsync(X509Certificate2 certificate)
        => new CertificateStatus(_servers, new DocumentWorld.ManualClock(Now), new RecordingLogger<CertificateStatus>())
            .CheckAsync([certificate, _authority.Root], new ListedCertificates([_authority.Root]), TestContext.Current.CancellationToken);

    /// <summary>
    /// The servers of the authority: each address has its answer, the others refuse the connection.
    /// </summary>
    private sealed class Servers : HttpMessageHandler, IHttpClientFactory
    {
        /// <summary>
        /// Gets the answers by address: the body of the request to the body of the answer.
        /// </summary>
        public Dictionary<string, Func<byte[], byte[]>> Answers { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Gets the addresses asked, in order.
        /// </summary>
        public List<string> Asked { get; } = [];

        /// <inheritdoc />
        public HttpClient CreateClient(string name)
        {
            Assert.Equal(CertificateStatus.HttpClientName, name);
            return new HttpClient(this, disposeHandler: false);
        }

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!.ToString();
            Asked.Add(address);
            if (!Answers.TryGetValue(address, out var answer))
            {
                throw new HttpRequestException("Connection refused");
            }

            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(answer(body)) };
        }
    }
}
