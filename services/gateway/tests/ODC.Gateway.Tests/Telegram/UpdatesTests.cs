using System.Net;
using System.Text.Json;
using ODC.Channels.Core.Protocol;
using ODC.Gateway.Tests.Support;

namespace ODC.Gateway.Tests.Telegram;

/// <summary>
/// What people write to the bot, on its way to the cabinet: only the five values a command needs, and one reader at a time.
/// </summary>
public sealed class UpdatesTests
{
    /// <summary>
    /// A request for the commands from the start.
    /// </summary>
    private const string FromStart = """{"offset":0}""";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_five_values_are_passed_on_and_the_text_is_cut()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        var text = new string('я', 255) + "😀 і ще багато слів";
        service.Telegram.Always(HttpStatusCode.OK, """
            {"ok":true,"result":[
              {"update_id":7,"message":{"message_id":3,"date":1,"chat":{"id":1001,"type":"private","username":"secret_name","first_name":"Оксана"},"from":{"id":5,"first_name":"Оксана","language_code":"uk"},"text":"/start ABC"}},
              {"update_id":8,"message":{"chat":{"id":1002,"type":"private"},"text":"LONG"}},
              {"update_id":9,"edited_message":{"chat":{"id":1003,"type":"private"}}}]}
            """.Replace("LONG", text, StringComparison.Ordinal));

        using var response = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, """{"offset":7}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updates = (await RunningService.ReadAsync(response)).GetProperty("updates");
        Assert.Equal("""{"updateId":7,"chatId":1001,"chatType":"private","languageCode":"uk","text":"/start ABC"}""", updates[0].GetRawText());

        // Never through the middle of a character of two parts.
        Assert.Equal(new string('я', 255), updates[1].GetProperty("text").GetString());
        Assert.Equal("""{"updateId":9}""", updates[2].GetRawText());

        var asked = service.Telegram.Body(0);
        Assert.Equal(new Uri($"https://api.telegram.org/bot{RunningService.Token}/getUpdates"), service.Telegram.Calls[0].Address);
        Assert.Equal((7, 25), (asked.GetProperty("offset").GetInt64(), asked.GetProperty("timeout").GetInt32()));
        Assert.Equal("""["message"]""", asked.GetProperty("allowed_updates").GetRawText());
    }

    [Fact]
    public async Task An_update_that_cannot_be_read_keeps_its_number()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        service.Telegram.Always(HttpStatusCode.OK, """{"ok":true,"result":[{"update_id":11,"message":{"chat":"broken"}}]}""");

        using var response = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);

        Assert.Equal("""[{"updateId":11}]""", (await RunningService.ReadAsync(response)).GetProperty("updates").GetRawText());
    }

    [Fact]
    public async Task A_second_reader_is_refused_while_the_first_one_waits()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        var isWaiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Telegram.Answer = async (_, cancellationToken) =>
        {
            isWaiting.TrySetResult();
            await end.Task.WaitAsync(cancellationToken);
            return (HttpStatusCode.OK, """{"ok":true,"result":[]}""");
        };

        var first = RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);
        await isWaiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        using var second = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);
        Assert.Equal((HttpStatusCode.Conflict, GatewayOutcomes.PollInProgress), (second.StatusCode, RunningService.OutcomeOf(second)));

        end.SetResult();
        using var answered = await first;
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        using var third = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    [Fact]
    public async Task A_telegram_that_refuses_or_is_silent_is_502()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        service.Telegram.Always(HttpStatusCode.TooManyRequests, """{"ok":false,"parameters":{"retry_after":17}}""");
        using var refused = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);
        Assert.Equal((HttpStatusCode.BadGateway, GatewayOutcomes.TelegramUnavailable), (refused.StatusCode, RunningService.OutcomeOf(refused)));
        Assert.Equal(TimeSpan.FromSeconds(17), refused.Headers.RetryAfter?.Delta);

        service.Telegram.Answer = static (_, _) => throw new HttpRequestException("No answer.");
        using var silent = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);
        Assert.Equal(HttpStatusCode.BadGateway, silent.StatusCode);
        Assert.Null(silent.Headers.RetryAfter);
    }

    [Fact]
    public async Task A_token_telegram_does_not_know_is_told_apart()
    {
        // The cabinet degrades its readiness over it: only the operator can put a new token in place (review R17-02).
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        service.Telegram.Always(HttpStatusCode.Unauthorized, """{"ok":false,"error_code":401,"description":"Unauthorized"}""");

        using var refused = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, FromStart);

        Assert.Equal((HttpStatusCode.BadGateway, GatewayOutcomes.TokenRefused), (refused.StatusCode, RunningService.OutcomeOf(refused)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"offset":"7"}""")]
    [InlineData("""{"offset":7,"offset":8}""")]
    [InlineData("null")]
    [InlineData("nothing")]
    public async Task A_request_of_another_form_is_400(string body)
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();

        using var response = await RunningService.AskAsync(client, GatewayRoutes.TelegramUpdates, body);

        Assert.Equal((HttpStatusCode.BadRequest, GatewayOutcomes.InvalidRequest), (response.StatusCode, RunningService.OutcomeOf(response)));
        Assert.Empty(service.Telegram.Calls);
    }

    [Fact]
    public void The_longest_answer_fits_the_limit_of_the_protocol()
    {
        var updates = Enumerable.Range(0, 20).Select(static i => new GatewayUpdate(long.MaxValue - i, long.MinValue, new string('я', GatewayLimits.MaxName), new string('я', GatewayLimits.MaxName), new string('я', GatewayLimits.MaxCommandText)));

        Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(new UpdatesAnswer([.. updates]), GatewayJson.Options).Length, 1, GatewayLimits.MaxBody);
    }
}
