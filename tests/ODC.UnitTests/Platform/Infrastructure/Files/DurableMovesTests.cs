using ODC.Platform.Infrastructure.Files;

namespace ODC.UnitTests.Platform.Infrastructure.Files;

/// <summary>
/// Renames followed by a synchronization of the folders they changed (review R5-V06): the audit archives and the backups
/// keep their new names after a power failure. On Windows the synchronization is nothing; on Unix the folder is opened and
/// written to the disk.
/// </summary>
public sealed class DurableMovesTests : IDisposable
{
    /// <summary>
    /// The folder of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_file_and_a_folder_are_renamed_with_their_content_on_every_system()
    {
        var file = Path.Combine(_folder.Path, "archive.tmp");
        File.WriteAllText(file, "записи");
        var other = Directory.CreateDirectory(Path.Combine(_folder.Path, "other")).FullName;

        DurableMoves.MoveFile(file, Path.Combine(_folder.Path, "archive.jsonl.odc"));
        Assert.False(File.Exists(file));
        Assert.Equal("записи", File.ReadAllText(Path.Combine(_folder.Path, "archive.jsonl.odc")));

        // Into another folder, replacing a file of the name: both folders are synchronized.
        File.WriteAllText(Path.Combine(other, "archive.jsonl.odc"), "старе");
        DurableMoves.MoveFile(Path.Combine(_folder.Path, "archive.jsonl.odc"), Path.Combine(other, "archive.jsonl.odc"), overwrite: true);
        Assert.Equal("записи", File.ReadAllText(Path.Combine(other, "archive.jsonl.odc")));

        var backup = Path.Combine(_folder.Path, "org-20261213-120000");
        DurableMoves.MoveFolder(other, backup);
        Assert.False(Directory.Exists(other));
        Assert.Equal("записи", File.ReadAllText(Path.Combine(backup, "archive.jsonl.odc")));

        DurableMoves.Sync(_folder.Path);
    }

    [Fact]
    public void On_unix_a_folder_is_written_to_the_disk_and_a_missing_one_is_an_error()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows journals the folders' entries: there is nothing to synchronize.");

        DurableMoves.Sync(_folder.Path);
        Assert.Throws<IOException>(() => DurableMoves.Sync(Path.Combine(_folder.Path, "missing")));
    }

    [Fact]
    public void On_windows_synchronizing_a_folder_is_nothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Unix synchronizes the folder.");

        DurableMoves.Sync(Path.Combine(_folder.Path, "missing"));
    }
}
