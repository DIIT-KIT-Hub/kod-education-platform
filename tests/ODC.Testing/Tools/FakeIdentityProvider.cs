using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ODC.Testing.Tools;

/// <summary>
/// An OpenID Connect provider in the test's process: its discovery document, its keys and its token endpoint stand behind the
/// HTTP client of the cabinet, and a test plays the person who signs in there. It checks what the cabinet sends as a real
/// one does (the client's secret, the redirect URI, PKCE, a code once), and everything it answers can be made hostile.
/// </summary>
/// <param name="time">The clock its tokens are issued by.</param>
public sealed class FakeIdentityProvider(TimeProvider time) : IDisposable
{
    /// <summary>The issuer.</summary>
    public const string Issuer = "https://login.idp.example";

    /// <summary>The issuer whose discovery document names another one.</summary>
    public const string MisnamedIssuer = "https://misnamed.idp.example";

    /// <summary>The issuer whose token endpoint its discovery document gives without TLS.</summary>
    public const string PlainIssuer = "https://plain.idp.example";

    /// <summary>The identifier of the cabinet.</summary>
    public const string ClientId = "odc-cabinet";

    /// <summary>The secret of the cabinet.</summary>
    public const string ClientSecret = "provider-test-secret";

    /// <summary>
    /// The codes that were given and not used.
    /// </summary>
    private readonly ConcurrentDictionary<string, Grant> _grants = new(StringComparer.Ordinal);

    /// <summary>
    /// The addresses asked.
    /// </summary>
    private readonly ConcurrentQueue<Uri> _requests = new();

    /// <summary>
    /// The key that signs.
    /// </summary>
    private RSA _key = RSA.Create(2048);

    /// <summary>
    /// The number of the key.
    /// </summary>
    private int _generation = 1;

    /// <summary>Gets or sets a value indicating whether the token endpoint fails.</summary>
    public bool IsDown { get; set; }

    /// <summary>Gets the identifier of the key that signs.</summary>
    public string KeyId => $"key-{_generation}";

    /// <summary>Gets the PEM of the public key: what an attacker would sign an HMAC with.</summary>
    public string PublicKeyPem => _key.ExportSubjectPublicKeyInfoPem();

    /// <summary>
    /// Writes a token with any header and signature.
    /// </summary>
    /// <param name="header">The header.</param>
    /// <param name="claims">The claims.</param>
    /// <param name="sign">Makes the signature of the first two parts.</param>
    /// <returns>The token.</returns>
    public static string Compose(JsonObject header, JsonObject claims, Func<byte[], byte[]> sign)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(sign);
        var signed = $"{Encode(header.ToJsonString())}.{Encode(claims.ToJsonString())}";
        return $"{signed}.{Base64Url.EncodeToString(sign(Encoding.ASCII.GetBytes(signed)))}";
    }

    /// <summary>
    /// How often an address was asked.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The number.</returns>
    public int CountOf(string path) => _requests.Count(r => r.AbsolutePath == path);

    /// <summary>
    /// Makes the handler of an HTTP client of the cabinet.
    /// </summary>
    /// <returns>The handler.</returns>
    public HttpMessageHandler Handler() => new Server(this);

    /// <summary>
    /// Replaces the key that signs, as providers do.
    /// </summary>
    public void RotateKey()
    {
        _key.Dispose();
        _key = RSA.Create(2048);
        _generation++;
    }

    /// <summary>
    /// The person signs in and the provider sends the browser back.
    /// </summary>
    /// <param name="authorizationUrl">The address the cabinet sent the browser to.</param>
    /// <param name="subject">The person's identifier.</param>
    /// <param name="email">Their address.</param>
    /// <param name="change">Changes the claims before they are signed.</param>
    /// <returns>The path and the query of the cabinet the browser is sent to.</returns>
    public string Approve(string authorizationUrl, string subject, string email, Action<JsonObject>? change = null)
    {
        var query = Query(new Uri(authorizationUrl).Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("openid email", query["scope"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(ClientId, query["client_id"]);
        var claims = Claims(query["nonce"], subject, email);
        change?.Invoke(claims);
        var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        _grants[code] = new Grant(query["code_challenge"], query["redirect_uri"], Sign(claims));
        return $"{new Uri(query["redirect_uri"]).AbsolutePath}?code={code}&state={Uri.EscapeDataString(query["state"])}";
    }

    /// <summary>
    /// The claims of a good token.
    /// </summary>
    /// <param name="nonce">The nonce.</param>
    /// <param name="subject">The person's identifier.</param>
    /// <param name="email">Their address.</param>
    /// <returns>The claims.</returns>
    public JsonObject Claims(string nonce, string subject, string email)
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        return new JsonObject
        {
            ["iss"] = Issuer,
            ["aud"] = ClientId,
            ["sub"] = subject,
            ["email"] = email,
            ["email_verified"] = true,
            ["nonce"] = nonce,
            ["iat"] = now,
            ["exp"] = now + 300,
        };
    }

    /// <summary>
    /// Signs claims with the key of the provider.
    /// </summary>
    /// <param name="claims">The claims.</param>
    /// <param name="change">Changes the header first.</param>
    /// <returns>The token.</returns>
    public string Sign(JsonObject claims, Action<JsonObject>? change = null)
    {
        var header = new JsonObject { ["alg"] = "RS256", ["typ"] = "JWT", ["kid"] = KeyId };
        change?.Invoke(header);
        return Compose(header, claims, data => _key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    /// <inheritdoc />
    public void Dispose() => _key.Dispose();

    /// <summary>
    /// Encodes a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Its base64url form.</returns>
    private static string Encode(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Reads a query or a form.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The values.</returns>
    private static Dictionary<string, string> Query(string text)
        => text.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(static pair => pair.Split('=', 2))
            .ToDictionary(static pair => WebUtility.UrlDecode(pair[0]), static pair => WebUtility.UrlDecode(pair[1]), StringComparer.Ordinal);

    /// <summary>
    /// Makes a JSON answer.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Json(HttpStatusCode status, JsonObject body)
        => new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    /// <summary>
    /// The discovery document of an issuer.
    /// </summary>
    /// <param name="host">The host asked.</param>
    /// <returns>The document.</returns>
    private static JsonObject Discovery(string host) => new()
    {
        ["issuer"] = "https://" + host == MisnamedIssuer ? Issuer : "https://" + host,
        ["authorization_endpoint"] = $"https://{host}/authorize",
        ["token_endpoint"] = ("https://" + host == PlainIssuer ? "http://" : "https://") + $"{host}/token",
        ["jwks_uri"] = $"https://{host}/keys",
        ["token_endpoint_auth_methods_supported"] = new JsonArray("client_secret_basic", "client_secret_post"),
    };

    /// <summary>
    /// The public key.
    /// </summary>
    /// <returns>The set of keys.</returns>
    private JsonObject Keys()
    {
        var key = _key.ExportParameters(includePrivateParameters: false);
        return new JsonObject
        {
            ["keys"] = new JsonArray(new JsonObject
            {
                ["kty"] = "RSA",
                ["use"] = "sig",
                ["alg"] = "RS256",
                ["kid"] = KeyId,
                ["n"] = Base64Url.EncodeToString(key.Modulus),
                ["e"] = Base64Url.EncodeToString(key.Exponent),
            }),
        };
    }

    /// <summary>
    /// Exchanges a code.
    /// </summary>
    /// <param name="form">The form of the cabinet.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Exchange(Dictionary<string, string> form)
    {
        if (IsDown)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        if (form.GetValueOrDefault("client_id") != ClientId || form.GetValueOrDefault("client_secret") != ClientSecret)
        {
            return Json(HttpStatusCode.Unauthorized, new JsonObject { ["error"] = "invalid_client" });
        }

        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(form.GetValueOrDefault("code_verifier") ?? string.Empty)));
        return _grants.TryRemove(form.GetValueOrDefault("code") ?? string.Empty, out var grant) && grant.Challenge == challenge && grant.RedirectUri == form.GetValueOrDefault("redirect_uri")
            ? Json(HttpStatusCode.OK, new JsonObject { ["access_token"] = "unused", ["token_type"] = "Bearer", ["id_token"] = grant.Token })
            : Json(HttpStatusCode.BadRequest, new JsonObject { ["error"] = "invalid_grant" });
    }

    /// <summary>
    /// A code that was given.
    /// </summary>
    /// <param name="Challenge">The PKCE challenge.</param>
    /// <param name="RedirectUri">The redirect URI.</param>
    /// <param name="Token">The token it is exchanged for.</param>
    private sealed record Grant(string Challenge, string RedirectUri, string Token);

    /// <summary>
    /// Answers the cabinet.
    /// </summary>
    /// <param name="provider">The provider.</param>
    private sealed class Server(FakeIdentityProvider provider) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!;
            provider._requests.Enqueue(address);
            if (!address.Host.EndsWith(".idp.example", StringComparison.Ordinal))
            {
                throw new HttpRequestException("No such host.");
            }

            return address.AbsolutePath switch
            {
                "/.well-known/openid-configuration" => Json(HttpStatusCode.OK, Discovery(address.Host)),
                "/keys" => Json(HttpStatusCode.OK, provider.Keys()),
                "/token" => provider.Exchange(Query(await request.Content!.ReadAsStringAsync(cancellationToken))),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }
    }
}
