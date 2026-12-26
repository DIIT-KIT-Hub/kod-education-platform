using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using ODC.Processing.Core.Security;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Makes the connection to the authentication server: straight to its address, with this process's certificate, to a server
/// whose certificate the one configured authority issued for that very name.
/// </summary>
internal static class AuthServerHandler
{
    /// <summary>
    /// Makes a handler; it reads the certificates anew, so replaced files are taken when the factory makes the next one.
    /// </summary>
    /// <param name="options">The settings, checked at the start.</param>
    /// <returns>The handler.</returns>
    public static SocketsHttpHandler Create(AuthServerOptions options)
    {
        var certificate = PemCertificates.LoadWithKey(options.CertificatePath, options.CertificateKeyPath);
        var authority = PinnedAuthority.Load(options.CertificateAuthorityPath);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(2),
            EnableMultipleHttp2Connections = true,

            // A server that vanished without a word is noticed soon: the person waits for the answer.
            KeepAlivePingDelay = TimeSpan.FromSeconds(10),
            KeepAlivePingTimeout = TimeSpan.FromSeconds(3),
            MaxResponseHeadersLength = 16,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            SslOptions = new SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                ClientCertificateContext = SslStreamCertificateContext.Create(certificate, additionalCertificates: null, offline: true),

                // The name of the server is still checked by the platform itself: no callback overrides its verdict.
                CertificateChainPolicy = authority.PolicyFor(PinnedAuthority.ServerUsage),
            },
        };
    }
}
