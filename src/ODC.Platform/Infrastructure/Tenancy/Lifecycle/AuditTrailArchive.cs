using System.Text;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Keeps the audit trail of an organization that is deleted (review I8.4): before its database is dropped, every entry
/// of its trail is written, as the database holds it (one JSON object per line), into
/// <c>{PrivateRoot}/platform/audit-archives/{CODE}-{moment}-{id}.jsonl.odc</c>, encrypted with the platform's key in the
/// <see cref="EncryptedFile"/> format and bound to the file's name. The platform keeps it after the organization's key
/// is gone; the operator reads it with the command <c>audit-archive FILE</c>.
/// </summary>
/// <param name="databases">The connections of the organizations' databases (the owner reads the trail).</param>
/// <param name="keys">The platform's key.</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class AuditTrailArchive(OrganizationDatabases databases, FileKeys keys, IOptions<StorageOptions> storage, IHostEnvironment environment, TimeProvider timeProvider)
{
    /// <summary>
    /// The folder of the archives inside the platform's folder.
    /// </summary>
    public const string FolderName = "audit-archives";

    /// <summary>
    /// The extension of an archive.
    /// </summary>
    public const string Extension = ".jsonl.odc";

    /// <summary>
    /// How long the reading of a trail may take (a large one is read row by row).
    /// </summary>
    private const int CommandTimeoutSeconds = 600;

    /// <summary>
    /// Gets the folder of the archives.
    /// </summary>
    public string Folder => Path.Combine(StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment)), FolderName);

    /// <summary>
    /// Writes the organization's audit trail into a new archive (through a temporary name, so a cut export leaves no
    /// archive that looks whole).
    /// </summary>
    /// <param name="organization">The organization (its database still exists).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive's file name and how many entries it holds.</returns>
    public async Task<(string File, long Entries)> ExportAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        Directory.CreateDirectory(Folder);
        var name = $"{organization.Code}-{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}-{organization.Id:N}{Extension}";
        var path = Path.Combine(Folder, name);
        var temporary = path + ".tmp";
        var key = await keys.GetPlatformKeyAsync(cancellationToken);
        long entries = 0;
        try
        {
            await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using var writer = EncryptedFile.Write(target, key, Binding(name));
                await using var connection = new NpgsqlConnection(databases.OwnerConnectionStringOf(organization));
                await connection.OpenAsync(cancellationToken);
                await using var command = new NpgsqlCommand("SELECT row_to_json(a)::text FROM audit_entries AS a ORDER BY a.occurred_at, a.id", connection) { CommandTimeout = CommandTimeoutSeconds };
                await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        await writer.WriteAsync(Encoding.UTF8.GetBytes(reader.GetString(0) + "\n"), cancellationToken);
                        entries++;
                    }
                }

                await writer.CompleteAsync(cancellationToken);
            }

            File.Move(temporary, path, overwrite: false);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }

        return (name, entries);
    }

    /// <summary>
    /// Opens an archive for reading (decrypted).
    /// </summary>
    /// <param name="name">The archive's file name (as the audit entry of the deletion names it).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The JSON lines, or <see langword="null"/> when no archive has the name.</returns>
    public async Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = Path.GetFileName(name);
        var path = Path.Combine(Folder, name);
        if (!name.EndsWith(Extension, StringComparison.Ordinal) || !File.Exists(path))
        {
            return null;
        }

        var key = await keys.GetPlatformKeyAsync(cancellationToken);
        return EncryptedFile.Read(File.OpenRead(path), key, Binding(name));
    }

    /// <summary>
    /// What an archive's encryption is bound to: its name, so one archive cannot pass for another.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The binding.</returns>
    private static string Binding(string name) => $"{FolderName}/{name}";
}
