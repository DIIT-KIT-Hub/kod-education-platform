using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The keys whose tokens this process accepts, each under its own <c>kid</c>. A process that issues tokens takes them from its
/// signing key; one beside an authentication server (<c>Hosting:Role=Web</c>) reads the public halves the operator gave it
/// (<see cref="JwtOptions.VerificationKeyPaths"/>), so whoever takes it over can check tokens and forge none.
/// </summary>
public sealed class JwtVerificationKeys : IDisposable
{
    /// <summary>
    /// The keys read here; those of a signing key are its own to dispose of.
    /// </summary>
    private readonly List<AsymmetricAlgorithm> _owned = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtVerificationKeys"/> class with the keys of the process that signs.
    /// </summary>
    /// <param name="signingKey">The signing key, which knows the further accepted ones.</param>
    public JwtVerificationKeys(JwtSigningKey signingKey)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        Keys = signingKey.VerificationKeys;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtVerificationKeys"/> class with the public keys of the settings; of a file
    /// with a private key only the public half is kept.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <param name="environment">The host environment (content root).</param>
    public JwtVerificationKeys(IOptions<JwtOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        foreach (var path in options.Value.VerificationKeyPaths.Where(static path => !string.IsNullOrWhiteSpace(path)))
        {
            _owned.Add(JwtKeyFile.LoadVerificationKey(Path.GetFullPath(path, environment.ContentRootPath)));
        }

        Keys = [.. _owned.Select(JwtKeyFile.WithId)];
    }

    /// <summary>
    /// Gets the keys.
    /// </summary>
    public IReadOnlyList<SecurityKey> Keys { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var key in Keys)
        {
            JwtKeyFile.Forget(key);
        }

        foreach (var key in _owned)
        {
            key.Dispose();
        }
    }
}
