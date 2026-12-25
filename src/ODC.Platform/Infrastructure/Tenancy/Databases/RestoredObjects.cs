using System.Text.Json;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The files of an organization's restore while they are in an object storage, which renames no folder. The restored files
/// are staged under a prefix of their own (<c>orgs/&lt;id&gt;.restore/</c>); then a marker object
/// (<c>orgs/&lt;id&gt;.restoring</c>) begins the replacement; then every staged file is copied over its name, the files the
/// backup does not have are deleted, the marker is written again with <see cref="ObjectRestoreMarker.InPlace"/>, and only
/// then are the staged files deleted. The marker goes last, by its caller. Each step may run again after a cut: until the
/// marker says the files are in place all the staged ones are there, and once it says so nothing but them is touched.
/// </summary>
/// <param name="objects">The object storage.</param>
/// <param name="organization">The organization.</param>
internal sealed class RestoredObjects(S3BlobStore objects, Guid organization)
{
    /// <summary>
    /// The prefix of the staged files.
    /// </summary>
    private readonly string _staged = BlobNames.RootOf(organization) + ".restore/";

    /// <summary>
    /// The prefix of the organization's files.
    /// </summary>
    private readonly string _live = BlobNames.PrefixOf(organization);

    /// <summary>
    /// The marker's name.
    /// </summary>
    private readonly string _marker = BlobNames.RootOf(organization) + OrganizationBackups.RestoringSuffix;

    /// <summary>
    /// Gets the marker's address, for the log.
    /// </summary>
    public string Address => objects.AddressOf(_marker);

    /// <summary>
    /// Stages the restored files in place of whatever an earlier restore left there.
    /// </summary>
    /// <param name="folder">The unpacked files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many there are; the bucket lists each with its size.</returns>
    public async Task<int> StageAsync(string folder, CancellationToken cancellationToken)
    {
        await objects.RemoveAllAsync(_staged, cancellationToken);
        return await objects.UploadFolderAsync(folder, _staged, cancellationToken);
    }

    /// <summary>
    /// Deletes the staged files of a restore that is given up (its marker was never written), as far as the storage answers.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task UnstageAsync()
    {
        try
        {
            await objects.RemoveAllAsync(_staged, CancellationToken.None);
        }
        catch (IOException)
        {
            // The next restore deletes them before it stages its own; the first failure counts.
        }
    }

    /// <summary>
    /// Reads the marker.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The marker, or <see langword="null"/> when no replacement is under way.</returns>
    /// <exception cref="InvalidOperationException">When it does not read.</exception>
    public async Task<ObjectRestoreMarker?> ReadAsync(CancellationToken cancellationToken)
    {
        await using var content = await objects.OpenReadAsync(_marker, cancellationToken);
        if (content is null)
        {
            return null;
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<ObjectRestoreMarker>(content, BackupFolder.Json, cancellationToken) is { Restore: not null } marker
                ? marker
                : throw new JsonException("It is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The marker of an unfinished restore ({Address}) does not read: the organization stays unavailable.", exception);
        }
    }

    /// <summary>
    /// Writes the marker.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task WriteAsync(ObjectRestoreMarker marker, CancellationToken cancellationToken)
        => objects.WriteAsync(_marker, replace: true, (target, token) => JsonSerializer.SerializeAsync(target, marker, BackupFolder.Json, token), cancellationToken);

    /// <summary>
    /// Removes the marker (a missing one is no failure).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task RemoveMarkerAsync(CancellationToken cancellationToken) => objects.RemoveAsync(_marker, cancellationToken);

    /// <summary>
    /// Puts the staged files in place of the organization's (the class's description).
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When staged files are missing: nothing is copied or deleted.</exception>
    public async Task PlaceAsync(ObjectRestoreMarker marker, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marker);
        if (!marker.InPlace)
        {
            HashSet<string> restored = new(StringComparer.Ordinal);
            await foreach (var file in objects.ListAsync(_staged, cancellationToken))
            {
                restored.Add(file.Name[_staged.Length..]);
            }

            if (restored.Count != marker.Files)
            {
                throw new InvalidOperationException($"{objects.AddressOf(_staged)} holds {restored.Count} files and the restore staged {marker.Files}: the organization's files are left as they are and the organization stays unavailable. Restore it again from the backup.");
            }

            await objects.ForEachAsync(_staged, (file, token) => objects.CopyAsync(file.Name, _live + file.Name[_staged.Length..], token), cancellationToken);
            await objects.ForEachAsync(_live, (file, token) => restored.Contains(file.Name[_live.Length..]) ? Task.CompletedTask : objects.RemoveAsync(file.Name, token), cancellationToken);
            await WriteAsync(marker with { InPlace = true }, cancellationToken);
        }

        await objects.RemoveAllAsync(_staged, cancellationToken);
    }

    /// <summary>
    /// Deletes everything of an organization that is deleted: its files, what a restore staged, the marker.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task; cut off, it goes on when run again.</returns>
    public async Task DeleteAllAsync(CancellationToken cancellationToken)
    {
        await objects.RemoveAllAsync(_live, cancellationToken);
        await objects.RemoveAllAsync(_staged, cancellationToken);
        await objects.RemoveAsync(_marker, cancellationToken);
    }
}
