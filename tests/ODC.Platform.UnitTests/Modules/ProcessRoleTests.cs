using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Modules;

namespace ODC.Platform.UnitTests.Modules;

/// <summary>
/// The role of a process (<c>Hosting:Role</c>): how it is read and what it stands for.
/// </summary>
public sealed class ProcessRoleTests
{
    [Theory]
    [InlineData(null, ProcessRole.All)]
    [InlineData("", ProcessRole.All)]
    [InlineData("All", ProcessRole.All)]
    [InlineData("web", ProcessRole.Web)]
    [InlineData(" Worker ", ProcessRole.Worker)]
    [InlineData("auth", ProcessRole.Auth)]
    public void The_role_is_read_by_its_name(string? value, ProcessRole expected)
        => Assert.Equal(expected, ProcessRoles.Read(Configuration(value)));

    [Theory]
    [InlineData("1")]
    [InlineData("Web,Worker")]
    [InlineData("server")]
    public void Anything_else_is_refused_by_the_name_of_the_setting(string value)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => ProcessRoles.Read(Configuration(value)));

        Assert.Contains(ProcessRoles.SettingKey, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("All", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ProcessRole.All, true, true, true)]
    [InlineData(ProcessRole.Web, true, false, false)]
    [InlineData(ProcessRole.Auth, false, true, false)]
    [InlineData(ProcessRole.Worker, false, false, true)]
    public void A_role_says_what_the_process_does(ProcessRole role, bool serves, bool issues, bool works)
    {
        // The first registration stands: the host's, before the platform's default.
        var found = new ServiceCollection().AddProcessRole(role).AddProcessRole(ProcessRole.All).FindProcessRole();

        Assert.Equal(role, found.Role);
        Assert.Equal(serves, found.ServesRequests);
        Assert.Equal(issues, found.IssuesTokens);
        Assert.Equal(serves || issues, found.AnswersRequests);
        Assert.Equal(works, found.RunsBackgroundWork);
    }

    [Fact]
    public void Without_a_role_one_process_does_everything()
        => Assert.Equal(ProcessRole.All, new ServiceCollection().FindProcessRole().Role);

    /// <summary>
    /// Builds a configuration with the setting.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>The configuration.</returns>
    private static IConfiguration Configuration(string? value)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = value }).Build();
}
