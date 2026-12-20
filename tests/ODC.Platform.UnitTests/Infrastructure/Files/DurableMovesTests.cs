using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// Renames followed by a synchronization of the folders they changed (review R5-V06): the audit archives and the backups
/// keep their new names after a power failure. On Unix the folder is opened and written to the disk; on Windows — a
/// developer's machine — it is not, and nothing is promised there about the moment a rename reaches the disk (review
/// R5-Y07).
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
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The folders are synchronized only on Unix.");

        DurableMoves.Sync(_folder.Path);
        Assert.Throws<IOException>(() => DurableMoves.Sync(Path.Combine(_folder.Path, "missing")));
    }

    [Fact]
    public void On_unix_a_file_is_not_synchronized_as_a_folder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The folders are synchronized only on Unix.");

        // Review R5-Y07 = R7-Y06: the C library's own open() with O_DIRECTORY refuses a path that is no folder (ENOTDIR),
        // so a file of the folder's name is never flushed in its place.
        var file = Path.Combine(_folder.Path, "not-a-folder");
        File.WriteAllText(file, "x");
        var refused = Assert.Throws<IOException>(() => DurableMoves.Sync(file));
        Assert.Contains("cannot be opened", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_flags_that_open_a_folder_are_those_of_this_system_and_processor()
    {
        // Review R5-Y07 = R7-Y06: O_RDONLY | O_DIRECTORY | O_CLOEXEC with the C library's values, which differ between
        // systems and, on Linux, between x86 and ARM.
        var flags = DurableMoves.DirectoryOpenFlags();
        if (OperatingSystem.IsLinux())
        {
            var arm = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture is System.Runtime.InteropServices.Architecture.Arm or System.Runtime.InteropServices.Architecture.Arm64 or System.Runtime.InteropServices.Architecture.Armv6;
            Assert.Equal(arm ? 0x84000 : 0x90000, flags);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Assert.Equal(0x1100000, flags);
        }
        else if (OperatingSystem.IsFreeBSD())
        {
            Assert.Equal(0x120000, flags);
        }
        else
        {
            Assert.Equal(0, flags);
        }

        // Read-only on every system: the access mode bits (O_ACCMODE) are zero.
        Assert.Equal(0, flags & 3);
    }

    [Fact]
    public void A_private_folder_is_created_with_the_missing_ones_above_it()
    {
        // Review R5-Y07: files synchronized inside a folder whose own entry never reached the disk are lost with it, so the
        // parent of every new folder is synchronized.
        var existing = _folder.Path;
        var folder = Path.Combine(existing, "backups", "audit");

        Assert.Equal([Path.Combine(existing, "backups"), existing], DurableMoves.ParentsOfNew(folder + Path.DirectorySeparatorChar));
        DurableMoves.CreatePrivateFolder(folder);

        Assert.True(Directory.Exists(folder));
        Assert.Empty(DurableMoves.ParentsOfNew(folder));
        DurableMoves.CreatePrivateFolder(folder);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
        }
    }

    [Fact]
    public void A_whole_tree_is_synchronized_and_stays_as_it_was()
    {
        var inner = Directory.CreateDirectory(Path.Combine(_folder.Path, "staged", "documents")).FullName;
        File.WriteAllText(Path.Combine(inner, "a.bin"), "вміст");
        File.WriteAllText(Path.Combine(_folder.Path, "staged", "b.bin"), string.Empty);

        DurableMoves.SyncTree(Path.Combine(_folder.Path, "staged"));

        Assert.Equal("вміст", File.ReadAllText(Path.Combine(inner, "a.bin")));
        Assert.Throws<DirectoryNotFoundException>(() => DurableMoves.SyncTree(Path.Combine(_folder.Path, "missing")));
    }

    [Fact]
    public void A_read_only_file_of_a_tree_is_synchronized_too_and_stays_read_only()
    {
        // Review R5-A02: a backup's files keep their permissions when they are unpacked; one without the right to write
        // ended a restore at its last step. Root may open any file for writing, so there the first way is taken.
        var tree = Directory.CreateDirectory(Path.Combine(_folder.Path, "staged")).FullName;
        var file = Path.Combine(tree, "a.bin");
        File.WriteAllText(file, "вміст");
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
        try
        {
            DurableMoves.SyncTree(tree);

            Assert.True(File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly));
            Assert.Equal("вміст", File.ReadAllText(file));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [Fact]
    public void A_file_of_a_tree_that_cannot_be_opened_at_all_is_an_error()
    {
        // Robust, not silent: nothing that was not written to the disk is reported as written.
        var tree = Directory.CreateDirectory(Path.Combine(_folder.Path, "staged")).FullName;
        var file = Path.Combine(tree, "a.bin");
        File.WriteAllText(file, "x");
        if (OperatingSystem.IsWindows())
        {
            using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.ThrowsAny<IOException>(() => DurableMoves.SyncTree(tree));
            return;
        }

        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Root opens every file.");
        File.SetUnixFileMode(file, UnixFileMode.None);
        Assert.Throws<UnauthorizedAccessException>(() => DurableMoves.SyncTree(tree));
    }

    [Fact]
    public void Only_a_file_system_that_cannot_synchronize_a_folder_is_forgiven()
    {
        // Review R5-Y07: a mounted share answers EBADF or ENOTSUP where a disk answers EINVAL; a failing disk is an error.
        Assert.True(DurableMoves.IsUnsupported(22));
        Assert.True(DurableMoves.IsUnsupported(9));
        Assert.Equal(OperatingSystem.IsLinux(), DurableMoves.IsUnsupported(95));
        Assert.False(DurableMoves.IsUnsupported(5));
        Assert.False(DurableMoves.IsUnsupported(28));
        Assert.False(DurableMoves.IsUnsupported(4));
    }

    [Fact]
    public void On_windows_synchronizing_a_folder_is_nothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Unix synchronizes the folder.");

        DurableMoves.Sync(Path.Combine(_folder.Path, "missing"));
    }
}
