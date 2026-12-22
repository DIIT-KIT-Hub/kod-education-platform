using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The reserve of the disk (audit RATE-01), measured on the real volume of a temporary folder.
/// </summary>
public sealed class StorageSpaceTests : IDisposable
{
    /// <summary>
    /// The content root.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Attachments_need_the_reserve_to_stay_free()
    {
        // The folder does not exist before the first file: its parent is measured.
        Assert.True(Space(reserve: 1).HasRoomFor(0));
        Assert.False(Space(reserve: 1).HasRoomFor(long.MaxValue / 2));
        Assert.False(Space(reserve: int.MaxValue).HasRoomFor(0));
        Assert.True(Space(reserve: 0).HasRoomFor(long.MaxValue / 2));
    }

    /// <summary>
    /// The disk under a private folder that does not exist yet.
    /// </summary>
    /// <param name="reserve">The reserve in megabytes.</param>
    /// <returns>The disk.</returns>
    private StorageSpace Space(int reserve)
        => new(Options.Create(new StorageOptions { PrivateRoot = Path.Combine(_folder.Path, "storage", "private"), AttachmentReserveMegabytes = reserve }), _folder.Environment);
}
