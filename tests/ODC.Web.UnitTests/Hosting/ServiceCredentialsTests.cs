using Microsoft.Extensions.Configuration;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The secrets systemd hands to the service (audit finding OPS-04) and the warning of data folders open to everybody.
/// </summary>
public sealed class ServiceCredentialsTests
{
    [Fact]
    public async Task A_credential_wins_over_the_other_sources_but_the_command_line()
    {
        using var folder = new TemporaryFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "ConnectionStrings__Database"), "Host=credential" + Environment.NewLine, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "Email__Password"), "credential", TestContext.Current.CancellationToken);
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Database"] = "Host=settings", ["Email:Password"] = "settings", ["Email:Host"] = "settings" };

        using var plain = new ConfigurationManager();
        plain.AddCommandLine(["--Email:Host=host-settings"]);
        plain.AddInMemoryCollection(settings);
        ServiceCredentials.Add(plain, folder.Path);
        Assert.Equal(("Host=credential", "credential", "settings"), (plain["ConnectionStrings:Database"]!, plain["Email:Password"]!, plain["Email:Host"]!));

        using var typed = new ConfigurationManager();
        typed.AddInMemoryCollection(settings);
        typed.AddCommandLine(["--Email:Password=typed"]);
        ServiceCredentials.Add(typed, folder.Path);
        Assert.Equal(("Host=credential", "typed"), (typed["ConnectionStrings:Database"]!, typed["Email:Password"]!));
    }

    [Fact]
    public void Without_the_variable_nothing_changes_and_a_missing_folder_is_an_error()
    {
        using var folder = new TemporaryFolder();
        using var configuration = new ConfigurationManager();
        var before = ((IConfigurationBuilder)configuration).Sources.Count;

        ServiceCredentials.Add(configuration, null);
        ServiceCredentials.Add(configuration, " ");

        Assert.Equal(before, ((IConfigurationBuilder)configuration).Sources.Count);
        Assert.Throws<DirectoryNotFoundException>(() => ServiceCredentials.Add(configuration, Path.Combine(folder.Path, "missing")));
    }

    [Fact]
    public void On_unix_a_folder_is_open_only_when_nothing_above_keeps_the_others_out()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Access lists decide on Windows: it is not checked.");
            return;
        }

        const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        const UnixFileMode Open = Private | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        using var folder = new TemporaryFolder();
        var inner = Path.Combine(folder.Path, "logs");
        Directory.CreateDirectory(inner);
        File.SetUnixFileMode(inner, Open);

        File.SetUnixFileMode(folder.Path, Open);
        Assert.True(DataFolders.IsOpenToOthers(folder.Path));
        Assert.True(DataFolders.IsOpenToOthers(inner));

        File.SetUnixFileMode(folder.Path, Private);
        Assert.False(DataFolders.IsOpenToOthers(folder.Path));
        Assert.False(DataFolders.IsOpenToOthers(inner));
        Assert.False(DataFolders.IsOpenToOthers(Path.Combine(folder.Path, "missing")));
    }
}
