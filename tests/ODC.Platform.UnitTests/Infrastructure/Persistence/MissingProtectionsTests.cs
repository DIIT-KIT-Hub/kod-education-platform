using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Modules;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// The start's warnings of protections the operator has not set (security review of 2026-12-28, R1, R9): each comes from the
/// process it is about. Found live on the stack: the authentication server and the worker, which take no files from people,
/// warned that uploads are not scanned while the web process scanned every one.
/// </summary>
public sealed class MissingProtectionsTests
{
    [Theory]
    [InlineData(ProcessRole.All, true)]
    [InlineData(ProcessRole.Worker, true)]
    [InlineData(ProcessRole.Web, false)]
    [InlineData(ProcessRole.Auth, false)]
    public void Only_a_process_that_does_the_background_work_warns_of_backups_nobody_scheduled(ProcessRole role, bool warns)
    {
        Assert.Equal(warns, MissingProtections.WarnsOfBackups(scheduled: false, Role(role)));
        Assert.False(MissingProtections.WarnsOfBackups(scheduled: true, Role(role)));
    }

    [Theory]
    [InlineData(ProcessRole.All, true)]
    [InlineData(ProcessRole.Web, true)]
    [InlineData(ProcessRole.Worker, false)]
    [InlineData(ProcessRole.Auth, false)]
    public void Only_a_process_that_takes_files_from_people_warns_of_uploads_nobody_scans(ProcessRole role, bool warns)
    {
        Assert.Equal(warns, MissingProtections.WarnsOfScan(configured: false, Role(role)));
        Assert.False(MissingProtections.WarnsOfScan(configured: true, Role(role)));
    }

    [Fact]
    public void A_process_without_a_role_does_everything_and_warns_of_both()
    {
        Assert.True(MissingProtections.WarnsOfBackups(scheduled: false, role: null));
        Assert.True(MissingProtections.WarnsOfScan(configured: false, role: null));
    }

    private static IProcessRole Role(ProcessRole role)
        => new ServiceCollection().AddProcessRole(role).BuildServiceProvider().GetRequiredService<IProcessRole>();
}
