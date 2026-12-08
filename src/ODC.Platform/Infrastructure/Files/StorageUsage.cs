using Microsoft.Extensions.Options;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): adds up the sizes of the organizations' folders

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// How much the files of an organization take (read-only: it opens no file, it only adds up their sizes).
/// </summary>
/// <param name="options">The storage options.</param>
/// <param name="environment">The host environment (the root of relative storage paths).</param>
public sealed class StorageUsage(IOptions<StorageOptions> options, IHostEnvironment environment)
{
    /// <summary>
    /// Adds up the files of an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>Their size in bytes (encrypted) and their number; zero when the folder is missing or unreadable.</returns>
    public (long Size, int Count) Of(Guid organizationId)
    {
        var folder = StorageOptions.OrganizationFolder(StorageOptions.RootOf(options.Value, environment), organizationId);
        if (!Directory.Exists(folder))
        {
            return (0, 0);
        }

        try
        {
            long size = 0;
            var count = 0;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                size += file.Length;
                count++;
            }

            return (size, count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }
}
