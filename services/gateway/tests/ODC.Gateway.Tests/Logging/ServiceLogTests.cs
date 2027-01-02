using System.Net;
using System.Text.Json;
using ODC.Channels.Core.Protocol;
using ODC.Gateway.Tests.Support;
using ODC.Processing.Core.Protocol;

namespace ODC.Gateway.Tests.Logging;

/// <summary>
/// The log of the gateway: a line of JSON per event, with the cabinet's trace, and never the token, a chat or a text.
/// </summary>
public sealed class ServiceLogTests
{
    /// <summary>
    /// A message of the cabinet.
    /// </summary>
    private const string Message = """{"chatId":1001001,"text":"Secret words"}""";

    [Fact]
    public async Task A_message_is_one_line_with_the_outcome_and_the_trace()
    {
        const string trace = "0123456789abcdef0123456789abcdef";
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        client.DefaultRequestHeaders.Add(ProcessingHeaders.TraceId, trace);
        using (var response = await RunningService.AskAsync(client, GatewayRoutes.TelegramMessages, Message))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var text = await service.StopAndReadLogAsync();
        var events = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => JsonElement.Parse(line)).ToList();
        var request = Assert.Single(events, static e => e.TryGetProperty("Client", out _));

        Assert.All(events, static e => Assert.Equal("gateway", e.GetProperty("Service").GetString()));
        Assert.Equal(trace, request.GetProperty("@tr").GetString());
        Assert.Equal("odc-worker", request.GetProperty("Client").GetString());
        Assert.StartsWith("Taken", request.GetProperty("Outcome").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_token_a_chat_and_a_text_are_in_no_line_and_no_answer()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        var address = $"https://api.telegram.org/bot{RunningService.Token}/sendMessage";
        var answers = new List<string>();

        service.Telegram.Always(HttpStatusCode.NotFound, $$"""{"ok":false,"description":"{{address}}"}""");
        await AskBothAsync();
        service.Telegram.Answer = (_, _) => throw new HttpRequestException(address);
        await AskBothAsync();

        // A failure nobody foresaw, whose message holds the whole address.
        service.Telegram.Answer = (_, _) => throw new InvalidOperationException(address);
        await AskBothAsync();

        var everything = string.Join('\n', [.. answers, await service.StopAndReadLogAsync()]);
        Assert.Contains(nameof(InvalidOperationException), everything, StringComparison.Ordinal);
        string[] secrets = [RunningService.Token, "not-a-real-token", "1001001", "Secret words"];
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, everything, StringComparison.Ordinal));

        async Task AskBothAsync()
        {
            foreach (var (route, body) in ((string, string)[])[(GatewayRoutes.TelegramMessages, Message), (GatewayRoutes.TelegramUpdates, """{"offset":0}""")])
            {
                using var response = await RunningService.AskAsync(client, route, body);
                answers.Add($"{response} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
            }
        }
    }
}
