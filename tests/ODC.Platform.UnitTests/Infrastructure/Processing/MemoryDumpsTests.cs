using ODC.Processing.Core.Security;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// The refusal of memory dumps every process of the cabinet begins with (security test of 2026-12-28, W4A-02: starts that
/// failed left files with the memory of the process, passwords and private keys in them).
/// </summary>
public sealed class MemoryDumpsTests
{
    [Theory]
    [InlineData("true")]
    [InlineData("TRUE")]
    public void Whoever_asks_for_the_dumps_keeps_them(string allow)
    {
        var before = MemoryDumps.AreDisabled();

        Assert.False(MemoryDumps.Disable(allow));
        Assert.Equal(before, MemoryDumps.AreDisabled());
    }

    [Fact]
    public void Outside_Linux_nothing_is_done_and_nothing_is_known()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux refuses the dumps: the other test.");

        Assert.False(MemoryDumps.Disable(null));
        Assert.Null(MemoryDumps.AreDisabled());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("1")]
    public void On_Linux_the_process_is_not_dumped_whatever_else_the_variable_says(string? allow)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux has the flag.");

        Assert.True(MemoryDumps.Disable(allow));
        Assert.True(MemoryDumps.AreDisabled());
    }
}
