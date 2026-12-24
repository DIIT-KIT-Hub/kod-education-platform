using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The PEM files of the token keys: an ECDSA P-256 key signs with ES256, an RSA key of at least 2048 bits with RS256
/// (RFC 7518 §3.3–3.4; RFC 9068 §2.1 names RS256), and nothing else is taken. The start checks the files before anything
/// uses them (<see cref="FindProblem"/>).
/// </summary>
public static class JwtKeyFile
{
    /// <summary>
    /// The smallest RSA key (RFC 7518 §3.3).
    /// </summary>
    public const int MinimumRsaBits = 2048;

    /// <summary>
    /// The object identifier of the NIST P-256 curve.
    /// </summary>
    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <summary>
    /// What nobody but the owner of a private key's file may do with it.
    /// </summary>
    private const UnixFileMode OthersAccess = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;

    /// <summary>
    /// Finds what keeps the configured key files from being used: a signing key other accounts read or write (Unix), or a
    /// file that holds no key of an accepted kind. A file that does not exist is no finding: reading it fails by itself.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <param name="contentRoot">The folder relative paths start from.</param>
    /// <returns>The problem for the operator, or <see langword="null"/>.</returns>
    public static string? FindProblem(JwtOptions options, string contentRoot)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(contentRoot);

        if (!string.IsNullOrWhiteSpace(options.SigningKeyPath))
        {
            var path = Path.GetFullPath(options.SigningKeyPath, contentRoot);
            if (IsOpenToOthers(path))
            {
                return $"Authentication:Jwt:SigningKeyPath: accounts other than its owner may read or write the private key '{path}', and whoever reads it issues tokens in anybody's name. Give it to the service's account alone (chown odc:odc, chmod 600; docs/DEPLOYMENT.md).";
            }

            if (DescribeFailure(path, file => LoadSigningKey(file, options.SigningKeyPassword)) is { } unusable)
            {
                return $"Authentication:Jwt:SigningKeyPath: {unusable}";
            }
        }

        return options.VerificationKeyPaths
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .Select(path => DescribeFailure(Path.GetFullPath(path, contentRoot), LoadVerificationKey))
            .Where(static failure => failure is not null)
            .Select(static failure => $"Authentication:Jwt:VerificationKeyPaths: {failure}")
            .FirstOrDefault();
    }

    /// <summary>
    /// Tells whether the group or other accounts may read or write a file on Unix.
    /// </summary>
    /// <param name="path">The file (a link is followed).</param>
    /// <returns><see langword="true"/> when they may; <see langword="false"/> also when the file does not exist, cannot be
    /// told or on Windows.</returns>
    public static bool IsOpenToOthers(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return false;
        }

        try
        {
            var file = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
            return (File.GetUnixFileMode(file) & OthersAccess) != UnixFileMode.None;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Loads a private key.
    /// </summary>
    /// <param name="path">The PEM file.</param>
    /// <param name="password">The password of an encrypted PKCS#8 key.</param>
    /// <returns>The key.</returns>
    internal static AsymmetricAlgorithm LoadSigningKey(string path, string? password)
    {
        var key = Load(path, password);
        try
        {
            EnsureAccepted(key, path);
            EnsurePrivate(key);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Loads the public half of a key, whatever the file holds.
    /// </summary>
    /// <param name="path">The PEM file.</param>
    /// <returns>The key.</returns>
    internal static AsymmetricAlgorithm LoadVerificationKey(string path)
    {
        using var loaded = Load(path, password: null);
        EnsureAccepted(loaded, path);
        return PublicHalfOf(loaded);
    }

    /// <summary>
    /// Copies the public half of a key into memory.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>A new key without private parameters.</returns>
    internal static AsymmetricAlgorithm PublicHalfOf(AsymmetricAlgorithm key) => key is RSA rsa
        ? RSA.Create(rsa.ExportParameters(includePrivateParameters: false))
        : ECDsa.Create(((ECDsa)key).ExportParameters(includePrivateParameters: false));

    /// <summary>
    /// Refuses a key that is neither ECDSA P-256 nor RSA of at least <see cref="MinimumRsaBits"/> bits.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="source">The file or the hardware the key came from.</param>
    internal static void EnsureAccepted(AsymmetricAlgorithm key, string source)
    {
        var accepted = key switch
        {
            ECDsa ecdsa => IsP256(ecdsa.ExportParameters(includePrivateParameters: false).Curve),
            RSA rsa => rsa.KeySize >= MinimumRsaBits,
            _ => false,
        };
        if (!accepted)
        {
            throw new InvalidOperationException($"The JWT key in '{source}' must be an ECDSA P-256 key (ES256) or an RSA key of at least {MinimumRsaBits} bits (RS256).");
        }
    }

    /// <summary>
    /// Names a key by its RFC 7638 thumbprint.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The key with its <c>kid</c>.</returns>
    internal static SecurityKey WithId(AsymmetricAlgorithm key)
    {
        var named = AsSecurityKey(key);
        named.KeyId = Base64UrlEncoder.Encode(named.ComputeJwkThumbprint());
        return named;
    }

    /// <summary>
    /// Gives a key the form the token library takes.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The key, without a <c>kid</c>.</returns>
    internal static SecurityKey AsSecurityKey(AsymmetricAlgorithm key)
        => key is RSA rsa ? new RsaSecurityKey(rsa) : new ECDsaSecurityKey((ECDsa)key);

    /// <summary>
    /// Reads a PEM file as an ECDSA key, else as an RSA key.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="password">The password of an encrypted PKCS#8 key.</param>
    /// <returns>The key.</returns>
    private static AsymmetricAlgorithm Load(string path, string? password)
    {
        var pem = File.ReadAllText(path);
        try
        {
            return Import(ECDsa.Create(), pem, password);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            return Import(RSA.Create(), pem, password);
        }
    }

    /// <summary>
    /// Imports a PEM text into a new key, which is disposed when it cannot take it.
    /// </summary>
    /// <param name="key">The new key.</param>
    /// <param name="pem">The text.</param>
    /// <param name="password">The password of an encrypted PKCS#8 key.</param>
    /// <returns>The same key.</returns>
    private static AsymmetricAlgorithm Import(AsymmetricAlgorithm key, string pem, string? password)
    {
        try
        {
            if (string.IsNullOrEmpty(password))
            {
                key.ImportFromPem(pem);
            }
            else
            {
                key.ImportFromEncryptedPem(pem, password);
            }

            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Refuses a public key (its private parameters cannot be exported).
    /// </summary>
    /// <param name="key">The key.</param>
    private static void EnsurePrivate(AsymmetricAlgorithm key)
    {
        if (key is RSA rsa)
        {
            var parameters = rsa.ExportParameters(includePrivateParameters: true);
            foreach (var secret in new[] { parameters.D, parameters.P, parameters.Q, parameters.DP, parameters.DQ, parameters.InverseQ })
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            return;
        }

        CryptographicOperations.ZeroMemory(((ECDsa)key).ExportParameters(includePrivateParameters: true).D);
    }

    /// <summary>
    /// Whether a curve is NIST P-256.
    /// </summary>
    /// <param name="curve">The curve.</param>
    /// <returns>The result.</returns>
    private static bool IsP256(ECCurve curve)
        => curve.IsNamed && (curve.Oid.Value == P256Oid || curve.Oid.FriendlyName is "nistP256" or "ECDSA_P256" or "secp256r1");

    /// <summary>
    /// Tries to load an existing key file.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="load">Loads it.</param>
    /// <returns>Why it cannot be loaded, or <see langword="null"/> when it can or does not exist.</returns>
    private static string? DescribeFailure(string path, Func<string, AsymmetricAlgorithm> load)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            load(path).Dispose();
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return $"the key '{path}' cannot be read ({exception.GetType().Name}): it must be a PEM file the service may read, with the right password when it is encrypted.";
        }
    }
}
