using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Opens the signing key kept in hardware (<see cref="JwtHardwareKeyOptions"/>): on Linux through an OpenSSL 3 provider, on
/// Windows through a CNG key storage provider. The key must be of a kind the tokens are signed with
/// (<see cref="JwtKeyFile.EnsureAccepted"/>) and make a signature its own public half confirms before anything uses it.
/// </summary>
public static class JwtHardwareKey
{
    /// <summary>
    /// The section named in the messages.
    /// </summary>
    private const string Section = JwtOptions.SectionName + ":HardwareKey";

    /// <summary>
    /// What a key signs to show that it works. A token's signing input holds no spaces, so this signature fits no token.
    /// </summary>
    private static readonly byte[] Probe = "ODC checks that the JWT signing key works"u8.ToArray();

    /// <summary>
    /// Finds what keeps the configured key from being used. The key is opened and signs once.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <returns>The problem for the operator, or <see langword="null"/>, also when no key in hardware is configured.</returns>
    public static string? FindProblem(JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!IsConfigured(options))
        {
            return null;
        }

        try
        {
            var (signing, publicHalf) = Open(options);
            signing.Dispose();
            publicHalf.Dispose();
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// Tells whether any setting of a key in hardware is filled in.
    /// </summary>
    /// <param name="options">The token options.</param>
    /// <returns>The result.</returns>
    public static bool IsConfigured(JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var key = options.HardwareKey;
        return key.MachineKey || !string.IsNullOrWhiteSpace(key.Provider) || !string.IsNullOrWhiteSpace(key.Key);
    }

    /// <summary>
    /// Finds what is wrong with the settings themselves, before any key is opened.
    /// </summary>
    /// <param name="options">The token options with a key in hardware.</param>
    /// <param name="isSupported">Whether this operating system can open one.</param>
    /// <returns>The problem for the operator, or <see langword="null"/>.</returns>
    internal static string? FindSettingsProblem(JwtOptions options, bool isSupported)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKeyPath))
        {
            return $"{Section} and Authentication:Jwt:SigningKeyPath are both set: the tokens are signed with one key, so leave only one of them (docs/DEPLOYMENT.md).";
        }

        if (string.IsNullOrWhiteSpace(options.HardwareKey.Provider) || string.IsNullOrWhiteSpace(options.HardwareKey.Key))
        {
            return $"{Section} needs both Provider and Key (docs/DEPLOYMENT.md).";
        }

        if (options.HardwareKey.Key.Contains("pin-value", StringComparison.OrdinalIgnoreCase))
        {
            return $"{Section}:Key holds a PIN (pin-value): keep the PIN in a file only the service's account reads and name it with pin-source=file:… (docs/DEPLOYMENT.md).";
        }

        return isSupported ? null : $"{Section} works only on Linux and Windows: use Authentication:Jwt:SigningKeyPath here (docs/DEPLOYMENT.md).";
    }

    /// <summary>
    /// Opens the key and has it sign once.
    /// </summary>
    /// <param name="options">The token options with a key in hardware.</param>
    /// <returns>The key that signs in the hardware, and its public half in memory; the caller disposes both.</returns>
    /// <exception cref="InvalidOperationException">The key cannot be used; the message is for the operator.</exception>
    internal static (AsymmetricAlgorithm Signing, AsymmetricAlgorithm PublicHalf) Open(JwtOptions options)
    {
        if (FindSettingsProblem(options, OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        try
        {
            return JwtHardwareLane.Run(() => OpenTested(options.HardwareKey));
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException or NotSupportedException)
        {
            // The key's URI stays out of the message: it tells where the PIN is kept.
            throw new InvalidOperationException(
                $"{Section}: the provider '{options.HardwareKey.Provider}' gives no key that signs ({exception.GetType().Name}: {exception.Message}). Check that the provider and its library are installed, that the key exists and that the service's account may use it (docs/DEPLOYMENT.md).",
                exception);
        }
    }

    /// <summary>
    /// Has a key sign and checks the signature with its public half.
    /// </summary>
    /// <param name="signing">The key.</param>
    /// <param name="publicHalf">Its public half.</param>
    /// <returns><see langword="true"/> when the signature is right.</returns>
    internal static bool Signs(AsymmetricAlgorithm signing, AsymmetricAlgorithm publicHalf)
    {
        if (signing is RSA rsa)
        {
#pragma warning disable S5542 // RS256 is RSASSA-PKCS1-v1_5 (RFC 7518 §3.3): the key is tried the way the tokens are signed.
            var signed = rsa.SignData(Probe, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return ((RSA)publicHalf).VerifyData(Probe, signed, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
#pragma warning restore S5542
        }

        var signature = ((ECDsa)signing).SignData(Probe, HashAlgorithmName.SHA256);
        return ((ECDsa)publicHalf).VerifyData(Probe, signature, HashAlgorithmName.SHA256);
    }

    /// <summary>
    /// Opens the key, checks its kind and has it sign once.
    /// </summary>
    /// <param name="options">The settings of the key.</param>
    /// <returns>The key and its public half.</returns>
    private static (AsymmetricAlgorithm Signing, AsymmetricAlgorithm PublicHalf) OpenTested(JwtHardwareKeyOptions options)
    {
        var hardware = OpenHardware(options);
        AsymmetricAlgorithm? publicHalf = null;
        try
        {
            JwtKeyFile.EnsureAccepted(hardware, $"{Section} ({options.Provider})");
            publicHalf = JwtKeyFile.PublicHalfOf(hardware);
            AsymmetricAlgorithm signing = hardware is RSA rsa
                ? new JwtHardwareRsa(rsa, ((RSA)publicHalf).ExportParameters(includePrivateParameters: false))
                : new JwtHardwareECDsa((ECDsa)hardware, ((ECDsa)publicHalf).ExportParameters(includePrivateParameters: false));
            if (!Signs(signing, publicHalf))
            {
                throw new CryptographicException("The signature does not match the public key.");
            }

            return (signing, publicHalf);
        }
        catch
        {
            publicHalf?.Dispose();
            hardware.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens the key the way of the operating system.
    /// </summary>
    /// <param name="options">The settings of the key.</param>
    /// <returns>The key.</returns>
    private static AsymmetricAlgorithm OpenHardware(JwtHardwareKeyOptions options)
    {
        if (OperatingSystem.IsLinux())
        {
            return OpenWithOpenSsl(options.Provider!, options.Key!.Trim());
        }

        if (OperatingSystem.IsWindows())
        {
            return OpenWithCng(options.Provider!.Trim(), options.Key!.Trim(), options.MachineKey);
        }

        throw new PlatformNotSupportedException("A key in hardware is opened only on Linux and Windows.");
    }

    /// <summary>
    /// Opens a key through OpenSSL's providers. .NET loads exactly the named ones into a library context of their own, which
    /// does not read <c>openssl.cnf</c>: a provider takes its settings from the environment and from the URI.
    /// </summary>
    /// <param name="providers">The names of the providers, separated by commas.</param>
    /// <param name="uri">The URI of the key.</param>
    /// <returns>The key.</returns>
    [SupportedOSPlatform("linux")]
    private static AsymmetricAlgorithm OpenWithOpenSsl(string providers, string uri)
    {
        var names = providers.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        using var handle = SafeEvpPKeyHandle.OpenKeyFromProvider(names, uri);
        try
        {
            return new ECDsaOpenSsl(handle);
        }
        catch (CryptographicException)
        {
            // Not an elliptic curve key: the handle itself does not tell its kind.
            return new RSAOpenSsl(handle);
        }
    }

    /// <summary>
    /// Opens a key of a CNG key storage provider. A provider that would ask a person for a PIN fails instead.
    /// </summary>
    /// <param name="provider">The name of the provider.</param>
    /// <param name="name">The name of the key.</param>
    /// <param name="machineKey">Whether the key belongs to the computer.</param>
    /// <returns>The key.</returns>
    [SupportedOSPlatform("windows")]
    private static AsymmetricAlgorithm OpenWithCng(string provider, string name, bool machineKey)
    {
        var scope = machineKey ? CngKeyOpenOptions.MachineKey : CngKeyOpenOptions.UserKey;

        // The algorithm objects keep a handle of their own.
        using var key = CngKey.Open(name, new CngProvider(provider), scope | CngKeyOpenOptions.Silent);
        return key.AlgorithmGroup == CngAlgorithmGroup.Rsa ? new RSACng(key) : new ECDsaCng(key);
    }
}
