using System.Net;
using System.Text;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Conversions;

/// <summary>
/// Documents converted by the service. A script stands for LibreOffice.
/// </summary>
public sealed class DocxToPdfEndpointTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_the_program_writes_is_the_answer_and_nothing_stays_on_the_disk()
    {
        await using var service = await RunningService.StartAsync(static folder =>
        {
            // What a service that was killed left behind.
            var stale = Directory.CreateDirectory(Path.Combine(folder, "work", "odc-processing", "stale"));
            File.WriteAllText(Path.Combine(stale.FullName, "document.docx"), "left");
            return [$"--Conversion:Command={Program(folder, "%PDF-made")}"];
        });
        using var client = service.Allowed("odc-worker");
        using var response = await ConvertAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("%PDF-made", await response.Content.ReadAsStringAsync(Token));
        Assert.Empty(Directory.Exists(service.WorkFolder) ? Directory.GetFileSystemEntries(service.WorkFolder) : []);
    }

    [Fact]
    public async Task A_program_that_writes_nothing_or_is_not_there_is_a_failure()
    {
        await using var silent = await RunningService.StartAsync(static folder => [$"--Conversion:Command={Program(folder, null)}"]);
        await using var without = await RunningService.StartAsync();

        RunningService[] services = [silent, without];
        foreach (var service in services)
        {
            using var client = service.Allowed();
            using var response = await ConvertAsync(client);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal(ProcessingOutcomes.Failed, RunningService.OutcomeOf(response));
        }
    }

    /// <summary>
    /// Sends the test's document.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>The answer.</returns>
    private static Task<HttpResponseMessage> ConvertAsync(HttpClient client)
        => client.PostAsync(new Uri(ProcessingRoutes.DocxToPdf, UriKind.Relative), new ByteArrayContent(RunningService.Fixture("order.docx")), Token);

    /// <summary>
    /// Writes a program that takes LibreOffice's arguments.
    /// </summary>
    /// <param name="folder">Where it goes.</param>
    /// <param name="result">What it writes as the PDF, or <see langword="null"/>.</param>
    /// <returns>Its path.</returns>
    private static string Program(string folder, string? result)
    {
        var sample = Path.Combine(folder, "result.bin");
        File.WriteAllText(sample, result ?? string.Empty, Encoding.ASCII);
        if (OperatingSystem.IsWindows())
        {
            var batch = Path.Combine(folder, "convert.cmd");
            var copy = result is null ? "rem nothing" : $"if \"%~1\"==\"--outdir\" copy /b \"{sample}\" \"%~2\\document.pdf\" >nul";
            File.WriteAllText(batch, $"@echo off\r\n:next\r\nif \"%~1\"==\"\" goto done\r\n{copy}\r\nshift\r\ngoto next\r\n:done\r\nexit /b 0", Encoding.ASCII);
            return batch;
        }

        var script = Path.Combine(folder, "convert.sh");
        var command = result is null ? ":" : $"if [ \"$1\" = \"--outdir\" ]; then cp \"{sample}\" \"$2/document.pdf\"; fi";
        File.WriteAllText(script, $"#!/bin/sh\nwhile [ $# -gt 0 ]; do\n{command}\nshift\ndone\nexit 0", Encoding.ASCII);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }
}
