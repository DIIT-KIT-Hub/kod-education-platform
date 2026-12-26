using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ODC.Platform.Modules;
using ODC.Processing.Core.Security;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The check of the channel's settings at the start, in every environment: a web process needs the address of the
/// authentication server, that server the address it listens at and the names it lets in, both their certificate and the
/// authority. The other roles need nothing.
/// </summary>
/// <param name="role">What this process does.</param>
internal sealed class AuthServerSettings(IProcessRole role) : IValidateOptions<AuthServerOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AuthServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var problem = role.Role switch
        {
            ProcessRole.Web => FindUrlProblem(options) ?? FindCertificateProblem(options),
            ProcessRole.Auth => FindListenerProblem(options) ?? FindCertificateProblem(options),
            _ => null,
        };
        return problem is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problem);
    }

    /// <summary>
    /// Finds what is wrong with the address of the server.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? FindUrlProblem(AuthServerOptions options)
    {
        if (Uri.TryCreate(options.Url, UriKind.Absolute, out var address)
            && address is { PathAndQuery: "/", Fragment: "", UserInfo: "" }
            && address.Scheme == Uri.UriSchemeHttps)
        {
            return null;
        }

        return "Authentication:Server:Url must be the https address of the authentication server without a path, for example https://auth:8444: a web process (Hosting:Role=Web) renews every sign-in there.";
    }

    /// <summary>
    /// Finds what is wrong with the listener.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? FindListenerProblem(AuthServerOptions options)
    {
        if (!IPEndPoint.TryParse(options.Listen, out var endpoint) || endpoint.Port == 0)
        {
            return "Authentication:Server:Listen must be the address and port the authentication server (Hosting:Role=Auth) answers the web processes at, for example 172.30.96.30:8444.";
        }

        return options.AllowedClients.Any(static client => !string.IsNullOrWhiteSpace(client))
            ? null
            : "Authentication:Server:AllowedClients must name the certificates of the web processes (their common names, for example odc-web): the authentication server lets nobody else in.";
    }

    /// <summary>
    /// Finds what keeps the certificates from being used.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? FindCertificateProblem(AuthServerOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.CertificatePath) || string.IsNullOrWhiteSpace(options.CertificateKeyPath) || string.IsNullOrWhiteSpace(options.CertificateAuthorityPath))
        {
            return "Authentication:Server needs CertificatePath, CertificateKeyPath and CertificateAuthorityPath: neither side of the channel speaks with one that shows no certificate.";
        }

        try
        {
            using var certificate = PemCertificates.LoadWithKey(options.CertificatePath, options.CertificateKeyPath);
            using var authority = PinnedAuthority.Load(options.CertificateAuthorityPath);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return $"The certificates of the section Authentication:Server cannot be read ({exception.GetType().Name}).";
        }
    }
}
