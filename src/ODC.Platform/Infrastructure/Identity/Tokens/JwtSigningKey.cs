using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// The private key that signs the tokens: ECDSA P-256 (ES256) or RSA of at least 2048 bits (RS256). It comes from the PEM
/// file in <see cref="JwtOptions.SigningKeyPath"/>, stays in its hardware (<see cref="JwtOptions.HardwareKey"/>, opened once
/// for the life of the server) or, without either, a P-256 key is generated once and stored encrypted with Data Protection
/// (whose keys are themselves encrypted at rest). The key identifier (<c>kid</c>) is its RFC 7638 JWK
/// thumbprint. While the key is being replaced, the tokens of further keys are accepted too
/// (<see cref="JwtOptions.VerificationKeyPaths"/>, RFC 7517 §4.5). Every key has exactly one algorithm
/// (<see cref="AlgorithmOf"/>, RFC 8725 §3.1).
/// </summary>
public sealed partial class JwtSigningKey : IDisposable
{
    /// <summary>
    /// The file with the generated key, relative to the content root.
    /// </summary>
    private const string GeneratedKeyFile = "App_Data/keys/jwt-signing-key.bin";

    /// <summary>
    /// The Data Protection purpose of the generated key.
    /// </summary>
    private const string ProtectorPurpose = "ODC.Authentication.JwtSigningKey.v1";

    /// <summary>
    /// The keys the tokens are checked with, the signing one first (of a key in hardware its public half).
    /// </summary>
    private readonly List<AsymmetricAlgorithm> _keys = [];

    /// <summary>
    /// The signing key in hardware, when it is configured.
    /// </summary>
    private readonly AsymmetricAlgorithm? _hardware;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<JwtSigningKey> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtSigningKey"/> class.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <param name="environment">The host environment (content root).</param>
    /// <param name="dataProtection">Protects the generated key at rest.</param>
    /// <param name="logger">The logger.</param>
    public JwtSigningKey(IOptions<JwtOptions> options, IHostEnvironment environment, IDataProtectionProvider dataProtection, ILogger<JwtSigningKey> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(dataProtection);

        _logger = logger;
        var settings = options.Value;
        if (JwtHardwareKey.IsConfigured(settings))
        {
            IsConfigured = true;
            (_hardware, var publicHalf) = JwtHardwareKey.Open(settings);
            _keys.Add(publicHalf);
        }
        else if (!string.IsNullOrWhiteSpace(settings.SigningKeyPath))
        {
            IsConfigured = true;
            FilePath = Path.GetFullPath(settings.SigningKeyPath, environment.ContentRootPath);
            _keys.Add(JwtKeyFile.LoadSigningKey(FilePath, settings.SigningKeyPassword));
        }
        else
        {
            FilePath = Path.GetFullPath(GeneratedKeyFile, environment.ContentRootPath);
            var (generated, replaced) = LoadOrGenerate(FilePath, dataProtection.CreateProtector(ProtectorPurpose), logger);
            _keys.Add(generated);
            ReplacedUnreadable = replaced;
        }

        _keys.AddRange(settings.VerificationKeyPaths
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .Select(path => JwtKeyFile.LoadVerificationKey(Path.GetFullPath(path, environment.ContentRootPath))));

        VerificationKeys = [.. _keys.Select(JwtKeyFile.WithId)];
        SecurityKey = VerificationKeys[0];
        if (_hardware is not null)
        {
            // The token library keeps what signs and checks by the key's thumbprint, which both halves share: with a factory
            // of its own the hardware never gets a token to check, nor the public half one to sign.
            var signing = JwtKeyFile.AsSecurityKey(_hardware);
            signing.KeyId = SecurityKey.KeyId;
            signing.CryptoProviderFactory = new CryptoProviderFactory();
            SecurityKey.CryptoProviderFactory = new CryptoProviderFactory();
            SecurityKey = signing;
            var algorithm = AlgorithmOf(signing);
            LogHardwareKey(logger, settings.HardwareKey.Provider, algorithm, signing.KeyId);
        }

        SigningCredentials = new SigningCredentials(SecurityKey, AlgorithmOf(SecurityKey));
    }

    /// <summary>
    /// Gets the signing key (with its <c>kid</c>).
    /// </summary>
    public SecurityKey SecurityKey { get; }

    /// <summary>
    /// Gets the keys whose tokens are accepted, each under its own <c>kid</c>: the signing key first.
    /// </summary>
    public IReadOnlyList<SecurityKey> VerificationKeys { get; }

    /// <summary>
    /// Gets the credentials that sign the tokens.
    /// </summary>
    public SigningCredentials SigningCredentials { get; }

    /// <summary>
    /// Gets a value indicating whether the operator named the key, a file or one in hardware (otherwise the
    /// cabinet generated it).
    /// </summary>
    public bool IsConfigured { get; }

    /// <summary>
    /// Gets the file of the signing key; a key in hardware has none.
    /// </summary>
    public string? FilePath { get; }

    /// <summary>
    /// Gets a value indicating whether the generated key could not be read and a new one took its place just now.
    /// </summary>
    public bool ReplacedUnreadable { get; }

    /// <summary>
    /// Gives the only algorithm a key is used with: the key decides it, never the token.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The JWS algorithm, or <see langword="null"/> for a key of another kind.</returns>
    public static string? AlgorithmOf(SecurityKey? key) => key switch
    {
        ECDsaSecurityKey => SecurityAlgorithms.EcdsaSha256,
        RsaSecurityKey => SecurityAlgorithms.RsaSha256,
        _ => null,
    };

    /// <summary>
    /// Tells whether the signing key still signs. Only hardware can stop: it makes a signature, which takes as long as the
    /// hardware does; a key in memory is not asked.
    /// </summary>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool CanSign()
    {
        if (_hardware is null)
        {
            return true;
        }

        try
        {
            return JwtHardwareKey.Signs(_hardware, _keys[0]);
        }
        catch (Exception exception) when (exception is CryptographicException or ObjectDisposedException)
        {
            LogHardwareFailed(_logger, exception);
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _hardware?.Dispose();
        foreach (var key in _keys)
        {
            key.Dispose();
        }
    }

    /// <summary>
    /// Loads the generated key, generating and storing it on first use (or when it can no longer be decrypted).
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="protector">The Data Protection protector.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The key, and whether it replaced one that could not be read.</returns>
    private static (ECDsa Key, bool Replaced) LoadOrGenerate(string path, IDataProtector protector, ILogger logger)
    {
        var replaced = false;
        if (File.Exists(path))
        {
            var ecdsa = ECDsa.Create();
            try
            {
                ecdsa.ImportPkcs8PrivateKey(protector.Unprotect(Convert.FromBase64String(File.ReadAllText(path).Trim())), out _);
                JwtKeyFile.EnsureAccepted(ecdsa, path);
                return (ecdsa, false);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                // The Data Protection keys were lost, or somebody changed the file: a new key means every access token is
                // renewed once, but the operator must know (JwtKeyMonitor writes it into the audit trail too).
                ecdsa.Dispose();
                replaced = true;
                LogKeyUnreadable(logger, path, exception);
            }
        }

        var generated = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Write(path, Convert.ToBase64String(protector.Protect(generated.ExportPkcs8PrivateKey())));
        LogKeyGenerated(logger, path);
        return (generated, replaced);
    }

    /// <summary>
    /// Writes the key file whole: a file beside it, only the service's account may read from its first byte, takes its
    /// place.
    /// </summary>
    /// <param name="path">The file path.</param>
    /// <param name="content">The content.</param>
    private static void Write(string path, string content)
    {
        var temporary = path + ".tmp";
        File.Delete(temporary);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temporary, options))
        {
            stream.Write(System.Text.Encoding.ASCII.GetBytes(content));
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Logs the generation of a signing key.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The key file.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Generated a new JWT signing key (ES256) in {Path}")]
    private static partial void LogKeyGenerated(ILogger logger, string path);

    /// <summary>
    /// Logs the key in hardware the tokens are signed with.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="keyId">The key's identifier.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The tokens are signed in hardware through the provider {Provider} ({Algorithm}, kid {KeyId})")]
    private static partial void LogHardwareKey(ILogger logger, string? provider, string? algorithm, string keyId);

    /// <summary>
    /// Logs a key in hardware that does not sign.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The hardware of the JWT signing key made no signature: nobody can sign in and no session is renewed until it works. After the hardware was restarted this server may need a restart too (docs/DEPLOYMENT.md)")]
    private static partial void LogHardwareFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a generated key that cannot be decrypted.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The key file.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The JWT signing key in {Path} cannot be read; a new key is generated. Unless the Data Protection keys were replaced on purpose, find out who changed the file or the keys (docs/INCIDENT-RESPONSE.md)")]
    private static partial void LogKeyUnreadable(ILogger logger, string path, Exception exception);
}
