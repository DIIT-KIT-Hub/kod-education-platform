using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.KeyPerFile;
using Microsoft.Extensions.FileProviders;

namespace ODC.Web.Hosting;

/// <summary>
/// The secrets systemd hands to the service (<c>LoadCredentialEncrypted=</c>, audit finding OPS-04): it decrypts them into a
/// folder in memory that only the service reads and names it in <c>CREDENTIALS_DIRECTORY</c>. Every file there is a
/// setting: its name is the key with <c>__</c> between the sections (<c>ConnectionStrings__Database</c>), its content the
/// value without the last line break. Unlike a variable of the environment, such a secret lies on the disk encrypted, is not
/// inherited by the programs the cabinet runs (<c>pg_dump</c>) and is not shown by <c>/proc</c>. They win over every other
/// source but the command line. Without the variable nothing changes.
/// </summary>
internal static class ServiceCredentials
{
    /// <summary>
    /// The variable systemd sets.
    /// </summary>
    public const string Variable = "CREDENTIALS_DIRECTORY";

    /// <summary>
    /// Adds the secrets to the settings, right below the command line.
    /// </summary>
    /// <param name="configuration">The settings.</param>
    /// <param name="folder">The value of <see cref="Variable"/>. A folder that does not exist is an error: the service was
    /// promised its secrets.</param>
    public static void Add(IConfigurationBuilder configuration, string? folder)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var source = new KeyPerFileConfigurationSource { FileProvider = new PhysicalFileProvider(folder), Optional = false };

        // The host's own settings begin with the command line too; the one of the application is the last source.
        var at = configuration.Sources.Count;
        if (at > 0 && configuration.Sources[at - 1] is CommandLineConfigurationSource)
        {
            at--;
        }

        configuration.Sources.Insert(at, source);
    }
}
