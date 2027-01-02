using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Telegram.Commands.CreateTelegramInvitation;
using ODC.Modules.Notifications.Telegram.Commands.UnlinkTelegram;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Modules.Notifications.Telegram.Queries.GetTelegramSettings;
using ODC.Modules.Notifications.Telegram.Services;
using ODC.Modules.Notifications.UnitTests.Delivery;
using ODC.Platform.Infrastructure.Gateway;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.UnitTests.Telegram;

/// <summary>
/// The bot in Telegram: linking a chat, the commands, the turn to read them and what a message may say.
/// </summary>
public sealed class TelegramTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The chat of the person.
    /// </summary>
    private const long Chat = 1001;

    /// <summary>
    /// The token of a bot that does not exist.
    /// </summary>
    private const string Token = "123456:not-a-real-token-of-any-bot";

    /// <summary>
    /// The cabinet with a bot.
    /// </summary>
    private readonly DeliveryCabinet _cabinet;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelegramTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public TelegramTests(PostgresDatabase database)
    {
        _cabinet = new DeliveryCabinet(database) { Telegram = new TelegramOptions { BotToken = Token, BotName = "odc_example_bot" } };
        _cabinet.Outside.Answer = static _ => (HttpStatusCode.OK, """{"ok":true,"result":[]}""");
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _cabinet.Dispose();

    [Fact]
    public async Task A_code_links_the_chat_once_and_the_owner_is_told()
    {
        var code = await InviteAsync(_cabinet.Person);
        Assert.False(await _cabinet.World.Master.TelegramLinkCodes.AnyAsync(c => c.CodeHash == code, Cancellation));

        await WriteAsync(Chat, $"/start {code}");

        var link = await _cabinet.World.Master.TelegramLinks.AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal((_cabinet.Person.Id, Chat), (link.UserId, link.ChatId));
        Assert.StartsWith("Telegram підключено", LastText(), StringComparison.Ordinal);
        Assert.Equal((AuditActions.TelegramLinked, _cabinet.Person.Id.ToString()), (_cabinet.Audit.Entries[^1].Action, _cabinet.Audit.Entries[^1].EntityId));
        Assert.Equal(_cabinet.Person.Email, Assert.Single(_cabinet.Sent).To);
        var settings = (await _cabinet.Services().SendAsync(new GetTelegramSettingsQuery())).Ok();
        Assert.Equal((true, "odc_example_bot"), (settings.Available, settings.BotName));
        Assert.NotNull(settings.LinkedAt);

        // Used once: another chat gets nothing for it.
        await WriteAsync(Chat + 1, $"/start {code}");
        Assert.StartsWith("Посилання вже не діє", LastText(), StringComparison.Ordinal);
        Assert.Equal(1, await _cabinet.World.Master.TelegramLinks.CountAsync(Cancellation));
    }

    [Fact]
    public async Task A_code_that_is_too_old_replaced_or_of_an_account_changed_since_links_nothing()
    {
        var replaced = await InviteAsync(_cabinet.Person);
        var old = await InviteAsync(_cabinet.Person);
        await WriteAsync(Chat, $"/start {replaced}");
        _cabinet.Clock.Advance(TelegramCodes.Lifetime);
        await WriteAsync(Chat, $"/start {old}");

        var stamped = await InviteAsync(_cabinet.Person);
        await _cabinet.World.Master.Users.Where(u => u.Id == _cabinet.Person.Id).ExecuteUpdateAsync(static set => set.SetProperty(static u => u.SecurityStamp, "changed"), Cancellation);
        await WriteAsync(Chat, $"/start {stamped}");
        await WriteAsync(Chat, "/start");
        await WriteAsync(Chat, "/start not-a-code");

        Assert.False(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));
        Assert.Empty(_cabinet.Audit.Entries);
    }

    [Fact]
    public async Task A_chat_belongs_to_one_account_and_an_account_has_one_chat()
    {
        await LinkAsync(_cabinet.Person, Chat);
        var other = _cabinet.World.HrA;
        await WriteAsync(Chat, $"/start {await InviteAsync(other)}");
        Assert.StartsWith("Цей чат уже підключено", LastText(), StringComparison.Ordinal);

        await LinkAsync(_cabinet.Person, Chat + 1);

        var link = await _cabinet.World.Master.TelegramLinks.AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal((_cabinet.Person.Id, Chat + 1), (link.UserId, link.ChatId));
    }

    [Fact]
    public async Task The_bot_and_the_profile_disconnect_only_the_persons_own_chat()
    {
        await LinkAsync(_cabinet.Person, Chat);
        Assert.True((await _cabinet.Services(_cabinet.World.HrA).SendAsync(new UnlinkTelegramCommand())).IsSuccess);
        await WriteAsync(Chat + 1, "/stop");
        Assert.True(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));

        await WriteAsync(Chat, "/stop");
        Assert.False(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));
        Assert.Equal(AuditActions.TelegramUnlinked, _cabinet.Audit.Entries[^1].Action);

        await LinkAsync(_cabinet.Person, Chat);
        Assert.True((await _cabinet.Services().SendAsync(new UnlinkTelegramCommand())).IsSuccess);
        Assert.False(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));
    }

    [Fact]
    public async Task Strangers_get_one_line_of_help_and_groups_nothing()
    {
        var services = _cabinet.Services();
        var commands = services.Get<TelegramCommands>();
        await commands.HandleAsync(Update(1, Chat, "Привіт"), Cancellation);
        await commands.HandleAsync(Update(2, Chat, "Привіт ще раз"), Cancellation);
        await commands.HandleAsync(Update(3, -5, "/start", "group"), Cancellation);
        await commands.HandleAsync(new TelegramUpdate(4, null), Cancellation);

        Assert.StartsWith("Цей бот надсилає сповіщення", TextOf(Assert.Single(_cabinet.Outside.Calls)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_commands_are_read_by_one_server_and_each_once()
    {
        var code = await InviteAsync(_cabinet.Person);
        _cabinet.Outside.Answer = call => (HttpStatusCode.OK, IsReading(call)
            ? $$$"""{"ok":true,"result":[{"update_id":7,"message":{"chat":{"id":{{{Chat}}},"type":"private"},"from":{"language_code":"uk"},"text":"/start {{{code}}}"}},{"update_id":8,"message":{"chat":{"id":{{{Chat}}},"type":"private"},"photo":[]}}]}"""
            : """{"ok":true}""");
        var first = _cabinet.Services().Get<TelegramPolling>();
        var second = _cabinet.Services().Get<TelegramPolling>();

        Assert.Equal(TelegramRound.Done, await first.RunOnceAsync(Cancellation));
        Assert.True(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));
        Assert.Equal(TelegramRound.NotMine, await second.RunOnceAsync(Cancellation));

        // The other server goes on once the first one stopped renewing its turn, after the last command read.
        _cabinet.Clock.Advance(TelegramPolling.Lease);
        _cabinet.Outside.Answer = static _ => (HttpStatusCode.OK, """{"ok":true,"result":[]}""");
        Assert.Equal(TelegramRound.Done, await second.RunOnceAsync(Cancellation));
        Assert.Equal(9, JsonElement.Parse(_cabinet.Outside.Calls[^1].Text).GetProperty("offset").GetInt64());
        Assert.Equal(TelegramRound.NotMine, await first.RunOnceAsync(Cancellation));

        await second.GiveBackAsync(Cancellation);
        Assert.Equal(TelegramRound.Done, await first.RunOnceAsync(Cancellation));
        _cabinet.Outside.AreDown = true;
        Assert.Equal(TelegramRound.Failed, await first.RunOnceAsync(Cancellation));
    }

    [Fact]
    public async Task A_message_says_only_what_happened_and_leads_to_the_cabinet()
    {
        await LinkAsync(_cabinet.Person, Chat);
        var notification = _cabinet.Plan(NotificationChannel.Telegram);

        Assert.Equal(1, await _cabinet.DeliverAsync());

        var sent = _cabinet.Outside.Calls[^1];
        Assert.Equal("api.telegram.org", sent.Address.Host);
        var message = JsonElement.Parse(sent.Text);
        Assert.Equal(Chat, message.GetProperty("chat_id").GetInt64());
        Assert.Equal("Документ очікує Вашого підпису", message.GetProperty("text").GetString());
        var button = message.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0];
        Assert.Equal($"https://odc.test/notifications/open/{notification.Id}", button.GetProperty("url").GetString());

        // Neither the title, nor the text, nor the organization, nor a name.
        var everything = string.Join('\n', message.GetProperty("text").GetString(), button.GetProperty("text").GetString(), button.GetProperty("url").GetString());
        string[] secrets = ["Наказ", "Таємний", "/o/", _cabinet.World.A.Name, _cabinet.Person.LastName, _cabinet.World.EmployeeS.LastName];
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, everything, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_message_whose_button_telegram_refuses_goes_without_the_button()
    {
        // Telegram takes a button only to an address it finds good: a cabinet inside a network, or on a developer's machine,
        // has none, and its messages were dropped without a word.
        await LinkAsync(_cabinet.Person, Chat);
        _cabinet.Outside.Answer = static call => call.Text.Contains("reply_markup", StringComparison.Ordinal)
            ? (HttpStatusCode.BadRequest, """{"ok":false,"error_code":400,"description":"Bad Request: inline keyboard button URL is invalid"}""")
            : (HttpStatusCode.OK, """{"ok":true}""");
        var notification = _cabinet.Plan(NotificationChannel.Telegram);
        var before = _cabinet.Outside.Calls.Count;

        Assert.Equal(1, await _cabinet.DeliverAsync());

        var sent = _cabinet.Outside.Calls.Skip(before).Select(static call => JsonElement.Parse(call.Text)).ToList();
        Assert.Equal(2, sent.Count);
        Assert.True(sent[0].TryGetProperty("reply_markup", out _));
        Assert.False(sent[1].TryGetProperty("reply_markup", out _));
        Assert.Equal("Документ очікує Вашого підпису", sent[1].GetProperty("text").GetString());
        Assert.Equal(Chat, sent[1].GetProperty("chat_id").GetInt64());
        Assert.NotEqual(DeliveryState.Waiting, await _cabinet.StateOfAsync(notification));

        // A message Telegram refuses for another reason is refused without the button too, and asked no third time.
        _cabinet.Outside.Answer = static _ => (HttpStatusCode.BadRequest, """{"ok":false,"error_code":400,"description":"Bad Request: chat not found"}""");
        _cabinet.Plan(NotificationChannel.Telegram);
        _cabinet.Clock.Advance(TimeSpan.FromMinutes(20));
        before = _cabinet.Outside.Calls.Count;
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.Equal(2, _cabinet.Outside.Calls.Count - before);
    }

    [Fact]
    public async Task Whoever_blocked_the_bot_is_disconnected()
    {
        await LinkAsync(_cabinet.Person, Chat);
        _cabinet.Outside.Answer = static _ => (HttpStatusCode.Forbidden, """{"ok":false,"error_code":403}""");
        _cabinet.Plan(NotificationChannel.Telegram);

        Assert.Equal(0, await _cabinet.DeliverAsync());

        Assert.False(await _cabinet.World.Master.TelegramLinks.AnyAsync(Cancellation));
        Assert.Equal(AuditActions.TelegramUnlinked, _cabinet.Audit.Entries[^1].Action);
    }

    [Fact]
    public async Task A_message_telegram_did_not_take_now_is_sent_later_but_not_a_day_later()
    {
        await LinkAsync(_cabinet.Person, Chat);
        _cabinet.Outside.Answer = static _ => (HttpStatusCode.TooManyRequests, """{"ok":false,"parameters":{"retry_after":30}}""");
        var notification = _cabinet.Plan(NotificationChannel.Telegram);
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Waiting, await _cabinet.StateOfAsync(notification));

        _cabinet.Outside.Answer = static _ => (HttpStatusCode.OK, """{"ok":true}""");
        _cabinet.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(1, await _cabinet.DeliverAsync());

        var late = _cabinet.Plan(NotificationChannel.Telegram);
        _cabinet.Clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.NotEqual(DeliveryState.Waiting, await _cabinet.StateOfAsync(late));
    }

    [Fact]
    public async Task A_failure_nobody_foresaw_leaves_the_message_to_be_sent_again()
    {
        // Review R4-E06: the record made before the sending stayed, and the next attempt took the message for sent.
        await LinkAsync(_cabinet.Person, Chat);
        _cabinet.Outside.Answer = static _ => throw new InvalidOperationException("Not one of the expected failures.");
        var notification = _cabinet.Plan(NotificationChannel.Telegram);
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Waiting, await _cabinet.StateOfAsync(notification));

        _cabinet.Outside.Answer = static _ => (HttpStatusCode.OK, """{"ok":true}""");
        _cabinet.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(1, await _cabinet.DeliverAsync());
    }

    [Fact]
    public async Task Without_a_bot_nothing_is_offered()
    {
        _cabinet.Telegram.BotToken = null;
        Assert.Equal(CreateTelegramInvitationHandler.UnavailableCode, (await _cabinet.Services().SendAsync(new CreateTelegramInvitationCommand())).Error?.Code);
        var settings = (await _cabinet.Services().SendAsync(new GetTelegramSettingsQuery())).Ok();
        Assert.False(settings.Available);
        Assert.Null(settings.BotName);
    }

    [Theory]
    [InlineData(Token, "odc_example_bot", 0, true)]
    [InlineData(null, null, 0, true)]
    [InlineData(Token, null, 0, false)]
    [InlineData("123456", "odc_example_bot", 0, false)]
    [InlineData("123456:not-a-real/../token-of-any-bot", "odc_example_bot", 0, false)]
    [InlineData(Token, "@odc_example_bot", 0, false)]
    [InlineData(null, "odc_example_bot", 123456, true)]
    [InlineData(null, "odc_example_bot", 0, false)]
    [InlineData(null, "odc_example_bot", -1, false)]
    [InlineData(null, null, 123456, false)]
    [InlineData(Token, "odc_example_bot", 654321, false)]
    public void The_settings_are_checked_and_never_repeated(string? token, string? name, long id, bool isValid)
    {
        var errors = new TelegramOptions { BotToken = token, BotName = name, BotId = id }.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(new object())).ToList();

        Assert.Equal(isValid, errors.Count == 0);
        Assert.All(errors, error => Assert.DoesNotContain(token ?? "?", error.ErrorMessage, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, Token, 0, ProcessRole.All, true)]
    [InlineData(false, null, 0, ProcessRole.Worker, true)]
    [InlineData(true, null, 123456, ProcessRole.Worker, true)]
    [InlineData(true, null, 123456, ProcessRole.All, true)]
    [InlineData(true, Token, 0, ProcessRole.Worker, false)]
    [InlineData(true, null, 0, ProcessRole.Worker, false)]
    [InlineData(false, null, 123456, ProcessRole.Worker, false)]
    [InlineData(false, null, 123456, ProcessRole.All, false)]
    [InlineData(false, null, 123456, ProcessRole.Web, true)]
    public void A_process_has_the_token_or_the_gateway_and_never_both(bool hasGateway, string? token, long id, ProcessRole role, bool isValid)
    {
        // A web process only offers the link to the bot: it needs its name and its number, and no way to Telegram.
        var gateway = Options.Create(new GatewayOptions { Url = hasGateway ? "https://gateway.test:8443" : string.Empty });
        var options = new TelegramOptions { BotToken = token, BotId = id, BotName = token is null && id == 0 ? null : "odc_example_bot" };

        var result = new TelegramSettings(gateway, new CurrentProcessRole(role)).Validate(null, options);

        Assert.Equal(isValid, result.Succeeded);
        Assert.DoesNotContain(Token, result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Through_the_gateway_a_cabinet_without_a_token_links_a_chat_and_sends()
    {
        _cabinet.Telegram.BotToken = null;
        _cabinet.Telegram.BotId = 123456;
        _cabinet.Gateway.Url = "https://gateway.test:8443";
        var code = await InviteAsync(_cabinet.Person);
        _cabinet.Outside.Answer = call => (HttpStatusCode.OK, call.Address.AbsolutePath.EndsWith("/updates", StringComparison.Ordinal)
            ? $$$"""{"updates":[{"updateId":7,"chatId":{{{Chat}}},"chatType":"private","languageCode":"uk","text":"/start {{{code}}}"}]}"""
            : """{"outcome":"Taken"}""");

        Assert.Equal(TelegramRound.Done, await _cabinet.Services().Get<TelegramPolling>().RunOnceAsync(Cancellation));
        _cabinet.Plan(NotificationChannel.Telegram);
        Assert.Equal(1, await _cabinet.DeliverAsync());

        Assert.True(await _cabinet.World.Master.TelegramLinks.AnyAsync(l => l.ChatId == Chat, Cancellation));
        var bot = await _cabinet.World.Master.TelegramBots.AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal((123456L, 8L), (bot.BotId, bot.NextUpdateId));
        Assert.Equal("Документ очікує Вашого підпису", TextOf(_cabinet.Outside.Calls[^1]));
        Assert.All(_cabinet.Outside.Calls, static call => Assert.Equal("gateway.test", call.Address.Host));
    }

    /// <summary>
    /// Whether a request reads the commands.
    /// </summary>
    /// <param name="call">The request.</param>
    /// <returns>The result.</returns>
    private static bool IsReading(OutsideServers.Call call) => call.Address.AbsolutePath.EndsWith("/getUpdates", StringComparison.Ordinal);

    /// <summary>
    /// A message to the bot.
    /// </summary>
    /// <param name="id">Its number.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="text">The text.</param>
    /// <param name="type">The kind of chat.</param>
    /// <returns>The update.</returns>
    private static TelegramUpdate Update(long id, long chat, string text, string type = "private")
        => new(id, new TelegramMessage(new TelegramChat(chat, type), new TelegramSender("uk"), text));

    /// <summary>
    /// The text of a message of the bot.
    /// </summary>
    /// <param name="call">The request.</param>
    /// <returns>The text.</returns>
    private static string TextOf(OutsideServers.Call call) => JsonElement.Parse(call.Text).GetProperty("text").GetString() ?? string.Empty;

    /// <summary>
    /// The text of the last message of the bot.
    /// </summary>
    /// <returns>The text.</returns>
    private string LastText() => TextOf(_cabinet.Outside.Calls[^1]);

    /// <summary>
    /// Asks for the link that connects Telegram.
    /// </summary>
    /// <param name="user">Who asks.</param>
    /// <returns>The code in the link.</returns>
    private async Task<string> InviteAsync(User user)
    {
        var invitation = (await _cabinet.Services(user).SendAsync(new CreateTelegramInvitationCommand())).Ok();
        const string beginning = "https://t.me/odc_example_bot?start=";
        Assert.StartsWith(beginning, invitation.Url, StringComparison.Ordinal);
        return invitation.Url[beginning.Length..];
    }

    /// <summary>
    /// Writes to the bot (a server of its own for every message, so no answer is held back).
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    private Task WriteAsync(long chat, string text) => _cabinet.Services().Get<TelegramCommands>().HandleAsync(Update(1, chat, text), Cancellation);

    /// <summary>
    /// Links a chat.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="chat">The chat.</param>
    /// <returns>A task.</returns>
    private async Task LinkAsync(User user, long chat) => await WriteAsync(chat, $"/start {await InviteAsync(user)}");
}
