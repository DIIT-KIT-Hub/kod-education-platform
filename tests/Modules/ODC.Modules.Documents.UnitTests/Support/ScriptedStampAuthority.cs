using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A time-stamping authority behind the HTTP client: it reads the request as a provider's server does and signs the answer
/// with the certificate the test gave it, unless the test spoils something.
/// </summary>
/// <param name="clock">The clock of the stamps.</param>
internal sealed class ScriptedStampAuthority(TimeProvider clock) : IHttpClientFactory
{
    /// <summary>
    /// Gets or sets the certificate of the service with its key.
    /// </summary>
    public required X509Certificate2 Service { get; set; }

    /// <summary>
    /// Gets or sets the HTTP status of the answers.
    /// </summary>
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>
    /// Gets or sets the PKI status of the answers: 0 is granted, 2 a rejection.
    /// </summary>
    public int PkiStatus { get; set; }

    /// <summary>
    /// Gets or sets the nonce written instead of the request's.
    /// </summary>
    public byte[]? Nonce { get; set; }

    /// <summary>
    /// Gets or sets the imprint written instead of the request's.
    /// </summary>
    public byte[]? Imprint { get; set; }

    /// <summary>
    /// Gets or sets the body sent instead of an answer.
    /// </summary>
    public byte[]? Body { get; set; }

    /// <summary>
    /// Gets the imprints asked for so far.
    /// </summary>
    public List<byte[]> Asked { get; } = [];

    /// <inheritdoc />
    public HttpClient CreateClient(string name) => new(new Server(this));

    /// <summary>
    /// Answers a request.
    /// </summary>
    /// <param name="query">The request (RFC 3161).</param>
    /// <returns>The answer.</returns>
    private byte[] Answer(byte[] query)
    {
        Assert.True(Rfc3161TimestampRequest.TryDecode(query, out var request, out _));
        Assert.True(request.RequestSignerCertificate);
        var imprint = request.GetMessageHash().ToArray();
        Asked.Add(imprint);
        var nonce = Nonce ?? request.GetNonce()!.Value.ToArray();
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteInteger(PkiStatus);
            }

            if (PkiStatus == 0)
            {
                writer.WriteEncodedValue(TimeStamps.Stamp(Imprint ?? imprint, request.HashAlgorithmId.Value!, nonce, Service, clock.GetUtcNow()));
            }
        }

        return writer.Encode();
    }

    /// <summary>
    /// The server of the authority.
    /// </summary>
    /// <param name="authority">What it answers with.</param>
    private sealed class Server(ScriptedStampAuthority authority) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("application/timestamp-query", request.Content!.Headers.ContentType?.MediaType);
            var query = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(authority.Status) { Content = new ByteArrayContent(authority.Body ?? authority.Answer(query)) };
        }
    }
}
