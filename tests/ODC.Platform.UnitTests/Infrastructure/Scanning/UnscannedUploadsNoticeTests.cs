using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Scanning;

namespace ODC.Platform.UnitTests.Infrastructure.Scanning;

/// <summary>
/// The reminder of every start that unscanned files are accepted.
/// </summary>
public sealed class UnscannedUploadsNoticeTests
{
    [Theory]
    [InlineData("Production", "clamd", UnscannedUploads.Accept, 1)]
    [InlineData("Staging", "clamd", UnscannedUploads.Accept, 1)]
    [InlineData("Production", "clamd", UnscannedUploads.Refuse, 0)]
    [InlineData("Production", "", UnscannedUploads.Accept, 0)]
    [InlineData("Development", "clamd", UnscannedUploads.Accept, 0)]
    public async Task Accepting_unscanned_files_is_a_warning_outside_development(string environment, string host, UnscannedUploads decision, int warnings)
    {
        var log = new RecordingLogger<UnscannedUploadsNotice>();
        var notice = new UnscannedUploadsNotice(Options.Create(new AntivirusOptions { Host = host, WhenUnavailable = decision }), new NamedEnvironment { EnvironmentName = environment }, log);

        await notice.StartAsync(TestContext.Current.CancellationToken);

        Assert.Equal(warnings, log.Messages.Count);
    }

    /// <summary>
    /// A host environment of a name.
    /// </summary>
    private sealed class NamedEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Production";

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "ODC.Web";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
