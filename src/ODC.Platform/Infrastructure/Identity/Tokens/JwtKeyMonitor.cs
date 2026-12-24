using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Tells the operator at every start what is wrong with the signing key of the tokens (JWT-N2): a generated key that could
/// not be read and was replaced (an entry of the platform's trail beside the critical line of <see cref="JwtSigningKey"/>),
/// a key file older than <see cref="JwtOptions.SigningKeyLongestAge"/>, and outside Development a key nobody configured. A
/// key in hardware has no file whose age could be told: when to replace it is for the operator's calendar.
/// </summary>
/// <param name="services">Gives the key and a scope for the audit entry.</param>
/// <param name="options">The token options.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class JwtKeyMonitor(
    IServiceScopeFactory services,
    IOptions<JwtOptions> options,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<JwtKeyMonitor> logger) : BackgroundService
{
    /// <summary>
    /// The name the entry is written under: nobody signed in did it.
    /// </summary>
    private const string Server = "Сервер";

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var key = scope.ServiceProvider.GetRequiredService<JwtSigningKey>();
            if (key.FilePath is { } path)
            {
                CheckFile(path, key.IsConfigured);
            }

            if (key.ReplacedUnreadable)
            {
                await scope.ServiceProvider.GetRequiredService<IAuditLogger>().WriteAsync(
                    AuditActions.SigningKeyReplaced,
                    null,
                    Server,
                    $"Ключ підпису токенів не вдалося прочитати, тож сервер створив новий ({key.SecurityKey.KeyId})",
                    stoppingToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception);
        }
    }

    /// <summary>
    /// Logs a generated key used outside Development.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The key file.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Authentication:Jwt:SigningKeyPath is not set: the tokens are signed with the key this server generated in {Path}. Name a key file of your own or a key in hardware (docs/DEPLOYMENT.md)")]
    private static partial void LogNotConfigured(ILogger logger, string path);

    /// <summary>
    /// Logs a key that is due for a replacement.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The key file.</param>
    /// <param name="days">The file's age in days.</param>
    /// <param name="longest">The longest age in days.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The JWT signing key in {Path} is {Days} days old, more than the {Longest} days of Authentication:Jwt:SigningKeyLongestAge: replace it (docs/DEPLOYMENT.md)")]
    private static partial void LogOld(ILogger logger, string path, int days, int longest);

    /// <summary>
    /// Logs a check that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The check of the JWT signing key failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Warns of a file nobody configured and of an old one.
    /// </summary>
    /// <param name="path">The key file.</param>
    /// <param name="isConfigured">Whether the operator named it.</param>
    private void CheckFile(string path, bool isConfigured)
    {
        if (!isConfigured && !environment.IsDevelopment())
        {
            LogNotConfigured(logger, path);
        }

        var age = timeProvider.GetUtcNow() - new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
        if (age > options.Value.SigningKeyLongestAge)
        {
            LogOld(logger, path, (int)age.TotalDays, (int)options.Value.SigningKeyLongestAge.TotalDays);
        }
    }
}
