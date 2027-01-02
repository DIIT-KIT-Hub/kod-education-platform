using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Reads the commands of the bot, a batch at a time. Telegram gives them to one reader, so the servers take turns by a lease
/// in the master database: a row taken by one statement and renewed with every request. A lock of the database would hold a
/// connection for the whole wait at Telegram.
/// </summary>
/// <param name="scopes">Creates the scopes of the work.</param>
/// <param name="transport">The way to Telegram.</param>
/// <param name="options">The bot.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TelegramPolling(IServiceScopeFactory scopes, ITelegramTransport transport, IOptions<TelegramOptions> options, TimeProvider time, ILogger<TelegramPolling> logger)
{
    /// <summary>
    /// How long a turn lasts without a renewal: longer than a request to Telegram may take.
    /// </summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromSeconds(90);

    /// <summary>
    /// This server's process.
    /// </summary>
    private readonly Guid _reader = Guid.NewGuid();

    /// <summary>
    /// Takes the turn, waits for the next commands and carries them out.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome of the round.</returns>
    public async Task<TelegramRound> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (await TakeTurnAsync(cancellationToken) is not { } offset)
        {
            return TelegramRound.NotMine;
        }

        if (await transport.ReadUpdatesAsync(offset, cancellationToken) is not { } updates)
        {
            return TelegramRound.Failed;
        }

        foreach (var update in updates.OrderBy(static u => u.UpdateId))
        {
            // Passed first: a command that fails is not repeated for ever, and one done twice would answer twice.
            if (!await PassAsync(update.UpdateId, cancellationToken))
            {
                return TelegramRound.NotMine;
            }

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TelegramCommands>().HandleAsync(update, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }

        return TelegramRound.Done;
    }

    /// <summary>
    /// Gives the turn back as the server stops, so another one goes on at once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many turns were given back.</returns>
    public async Task<int> GiveBackAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = time.GetUtcNow();
        return await master.TelegramBots.Where(b => b.ReadBy == _reader).ExecuteUpdateAsync(set => set.SetProperty(static b => b.ReadUntil, now), cancellationToken);
    }

    /// <summary>
    /// Logs a command that failed. Nothing of the command is in the line.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A command sent to the Telegram bot failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Takes or renews the turn.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first update not read yet, or <see langword="null"/> while another server reads.</returns>
    private async Task<long?> TakeTurnAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = time.GetUtcNow();
        var until = now + Lease;
        var bot = options.Value.BotId;
        var taken = await master.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO telegram_bots AS b (bot_id, next_update_id, read_by, read_until) VALUES ({bot}, 0, {_reader}, {until})
            ON CONFLICT (bot_id) DO UPDATE SET read_by = excluded.read_by, read_until = excluded.read_until
            WHERE b.read_by = excluded.read_by OR b.read_until <= {now}
            """,
            cancellationToken);
        if (taken == 0)
        {
            return null;
        }

        return await master.TelegramBots.Where(b => b.BotId == bot).Select(static b => b.NextUpdateId).SingleAsync(cancellationToken);
    }

    /// <summary>
    /// Marks an update read, while the turn is still this server's.
    /// </summary>
    /// <param name="updateId">The update.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was marked.</returns>
    private async Task<bool> PassAsync(long updateId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var bot = options.Value.BotId;
        var next = updateId + 1;
        var until = time.GetUtcNow() + Lease;
        return await master.TelegramBots.Where(b => b.BotId == bot && b.ReadBy == _reader).ExecuteUpdateAsync(
            set => set.SetProperty(static b => b.NextUpdateId, next).SetProperty(static b => b.ReadUntil, until),
            cancellationToken) > 0;
    }
}
