using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The token of the Telegram bot (<c>/health/ready</c>): degraded while Telegram answers that it does not know it. A Telegram
/// that is down degrades nothing, since nobody here can repair it; a token taken back waits for the operator, and until the
/// new one is in place no notification reaches Telegram, though everything else works.
/// </summary>
/// <param name="token">What Telegram said of the token last.</param>
internal sealed class BotTokenHealthCheck(BotTokenState token) : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(token.IsRefused
            ? HealthCheckResult.Degraded("Telegram does not know the token of the bot (401): put the new token of @BotFather in place and restart what holds it. The notifications for Telegram wait.")
            : HealthCheckResult.Healthy());
}
