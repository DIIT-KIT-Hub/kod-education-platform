using System.Net;
using System.Text.Json;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Logging;

/// <summary>
/// The log of the service: a line of JSON per event, with the cabinet's trace and never anything a client wrote freely.
/// </summary>
public sealed class ServiceLogTests
{
    [Fact]
    public async Task A_request_is_one_line_with_the_template_the_text_and_the_trace()
    {
        const string trace = "0123456789abcdef0123456789abcdef";
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        await SendAsync(client, trace);
        await SendAsync(client, "<script>\"forged\"</script>");
        await service.StopAsync();

        var text = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(service.LogFolder)), TestContext.Current.CancellationToken);
        var events = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => JsonDocument.Parse(line).RootElement).ToList();
        var requests = events.Where(static e => e.TryGetProperty("Client", out _)).ToList();

        Assert.All(events, static e => Assert.Equal("processing", e.GetProperty("Service").GetString()));
        Assert.All(events, static e => Assert.True(e.TryGetProperty("@t", out _) && e.TryGetProperty("@mt", out _) && e.TryGetProperty("@m", out _)));
        Assert.Equal(2, requests.Count);
        Assert.Contains("{Client}", requests[0].GetProperty("@mt").GetString(), StringComparison.Ordinal);
        Assert.Contains("odc-web", requests[0].GetProperty("@m").GetString(), StringComparison.Ordinal);
        Assert.Equal(trace, requests[0].GetProperty("@tr").GetString());
        Assert.False(requests[1].TryGetProperty("@tr", out _));
        Assert.DoesNotContain("forged", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Sends an image with a trace.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="trace">The trace.</param>
    /// <returns>A task.</returns>
    private static async Task SendAsync(HttpClient client, string trace)
    {
        client.DefaultRequestHeaders.Remove(ProcessingHeaders.TraceId);
        client.DefaultRequestHeaders.Add(ProcessingHeaders.TraceId, trace);
        using var response = await RunningService.SendImageAsync(client, new ByteArrayContent(RunningService.Fixture("page.png")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}
