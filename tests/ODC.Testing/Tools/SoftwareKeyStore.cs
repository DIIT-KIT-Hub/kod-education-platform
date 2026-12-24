using System.Runtime.Versioning;
using System.Security.Cryptography;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Testing.Tools;

/// <summary>
/// Keys opened by the very code that opens a key in hardware, kept in software: on Linux OpenSSL's provider <c>default</c>
/// with a PEM file, on Windows the Microsoft Software Key Storage Provider with keys of names nobody else has, deleted at
/// the end. On another system the test is skipped: it has nothing to test there.
/// </summary>
internal sealed class SoftwareKeyStore : IDisposable
{
    /// <summary>
    /// The files of the keys on Linux.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The names of the keys on Windows.
    /// </summary>
    private readonly List<string> _names = [];

    /// <summary>
    /// Gets the provider of this system.
    /// </summary>
    public static string Provider => OperatingSystem.IsWindows() ? "Microsoft Software Key Storage Provider" : "default";

    /// <summary>
    /// Skips the current test on a system that opens no key in hardware.
    /// </summary>
    public static void SkipWithoutSupport()
        => Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "A key in hardware is opened only on Linux and Windows.");

    /// <summary>
    /// Creates a key.
    /// </summary>
    /// <param name="kind"><c>P-256</c>, <c>P-384</c> or the number of bits of an RSA key.</param>
    /// <returns>The settings that open it.</returns>
    public JwtHardwareKeyOptions Create(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (OperatingSystem.IsWindows())
        {
            var name = $"odc-tests-{Guid.NewGuid():N}";
            CreateCngKey(name, kind);
            _names.Add(name);
            return new JwtHardwareKeyOptions { Provider = Provider, Key = name };
        }

        var path = Path.Combine(_folder.Path, $"{Guid.NewGuid():N}.pem");
        using var key = CreateKey(kind);
        File.WriteAllText(path, key.ExportPkcs8PrivateKeyPem());
        return new JwtHardwareKeyOptions { Provider = Provider, Key = new Uri(path).AbsoluteUri };
    }

    /// <summary>
    /// Names a key that does not exist.
    /// </summary>
    /// <returns>The settings.</returns>
    public JwtHardwareKeyOptions Missing()
    {
        var name = $"odc-tests-missing-{Guid.NewGuid():N}";
        return new JwtHardwareKeyOptions
        {
            Provider = Provider,
            Key = OperatingSystem.IsWindows() ? name : new Uri(Path.Combine(_folder.Path, name)).AbsoluteUri,
        };
    }

    /// <summary>
    /// Writes the public half of a key as the operator does for a replacement.
    /// </summary>
    /// <param name="key">The settings of a key of this store.</param>
    /// <returns>The PEM file.</returns>
    public string WritePublicHalf(JwtHardwareKeyOptions key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var path = Path.Combine(_folder.Path, $"{Guid.NewGuid():N}.pub.pem");
        File.WriteAllText(path, OperatingSystem.IsWindows() ? ExportCngPublicKey(key.Key!) : ExportFilePublicKey(key.Key!));
        return path;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var name in _names)
            {
                DeleteCngKey(name);
            }
        }

        _folder.Dispose();
    }

    /// <summary>
    /// Creates a key in memory.
    /// </summary>
    /// <param name="kind">Its kind.</param>
    /// <returns>The key.</returns>
    private static AsymmetricAlgorithm CreateKey(string kind) => kind switch
    {
        "P-256" => ECDsa.Create(ECCurve.NamedCurves.nistP256),
        "P-384" => ECDsa.Create(ECCurve.NamedCurves.nistP384),
        _ => RSA.Create(int.Parse(kind, System.Globalization.CultureInfo.InvariantCulture)),
    };

    /// <summary>
    /// Reads the public half of a key file.
    /// </summary>
    /// <param name="uri">The URI of the file.</param>
    /// <returns>The PEM text.</returns>
    private static string ExportFilePublicKey(string uri)
    {
        using var key = JwtKeyFile.LoadVerificationKey(new Uri(uri).LocalPath);
        return key.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>
    /// Creates a key in the software provider of Windows, for this account and not exportable.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="kind">Its kind.</param>
    [SupportedOSPlatform("windows")]
    private static void CreateCngKey(string name, string kind)
    {
        var parameters = new CngKeyCreationParameters { Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider };
        var algorithm = kind switch
        {
            "P-256" => CngAlgorithm.ECDsaP256,
            "P-384" => CngAlgorithm.ECDsaP384,
            _ => CngAlgorithm.Rsa,
        };
        if (algorithm == CngAlgorithm.Rsa)
        {
            var bits = int.Parse(kind, System.Globalization.CultureInfo.InvariantCulture);
            parameters.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(bits), CngPropertyOptions.None));
        }

        CngKey.Create(algorithm, name, parameters).Dispose();
    }

    /// <summary>
    /// Reads the public half of a key of the software provider.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The PEM text.</returns>
    [SupportedOSPlatform("windows")]
    private static string ExportCngPublicKey(string name)
    {
        using var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        using AsymmetricAlgorithm algorithm = key.AlgorithmGroup == CngAlgorithmGroup.Rsa ? new RSACng(key) : new ECDsaCng(key);
        return algorithm.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>
    /// Deletes a key this store created.
    /// </summary>
    /// <param name="name">Its name.</param>
    [SupportedOSPlatform("windows")]
    private static void DeleteCngKey(string name)
    {
        using var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        key.Delete();
    }
}
