using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the audit entry of a refused file is written in a scope of its own in the organization of the request, never in another one

namespace ODC.Platform.Infrastructure.Scanning;

/// <summary>
/// The one call every upload path makes before it stores a file a person sent: after its cheap checks and the reservation
/// of the space, before the file is processed or stored. The upload is scanned as it came, never a rendition of it.
/// Without a configured scanner it does nothing and does not touch the file.
/// </summary>
/// <param name="scanner">The scanner.</param>
/// <param name="shares">The shares of the people in its lane.</param>
/// <param name="requests">Tells whose request brings the file.</param>
/// <param name="options">The settings.</param>
/// <param name="scopes">The scopes the audit entries are written in.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="throttle">Keeps a scanner that is down from filling the log.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The cabinet's metrics.</param>
public sealed partial class UploadScan(
    IFileScanner scanner,
    ScanFairness shares,
    IHttpContextAccessor requests,
    IOptions<AntivirusOptions> options,
    IServiceScopeFactory scopes,
    OrganizationContext organization,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<UploadScan> logger,
    OdcMetrics? metrics = null) : IUploadScan
{
    /// <summary>
    /// The error code of a file with malware.
    /// </summary>
    public const string InfectedCode = "file_infected";

    /// <summary>
    /// The error code of a file the scanner gave up part of the way.
    /// </summary>
    public const string TooComplexCode = "file_not_scannable";

    /// <summary>
    /// The error code of a file the scanner could not scan.
    /// </summary>
    public const string UnavailableCode = "scanner_unavailable";

    /// <summary>
    /// When to send a file again that could not be scanned.
    /// </summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The longest an audit entry may take: the client's token does not end it, this does.
    /// </summary>
    private static readonly TimeSpan AuditTimeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public async Task<Error?> RefuseAsync(FileUpload upload, string kind, AuditTrail trail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        if (!scanner.IsConfigured)
        {
            return null;
        }

        var content = upload.Content;
        if (!content.CanSeek)
        {
            throw new ArgumentException("The upload must be seekable to be scanned before it is stored.", nameof(upload));
        }

        // The server's own work has no person to be fair to.
        var person = FindPerson();
        using var place = person is null ? null : await shares.EnterAsync(person, cancellationToken);
        if (person is not null && place is null)
        {
            // Never decided by WhenUnavailable: a person with a full line of their own would have files stored unscanned.
            metrics?.RecordScan("unavailable");
            if (throttle.Count("antivirus-share") is { } count)
            {
                LogOverShare(count);
            }

            return NotNow();
        }

        var start = content.Position;
        var result = await scanner.ScanAsync(content, upload.Length, kind, cancellationToken);
        content.Position = start;
        switch (result.Outcome)
        {
            case ScanOutcome.Clean:
                metrics?.RecordScan("clean");
                return null;

            case ScanOutcome.Infected:
                metrics?.RecordScan("infected");
                await RecordMalwareAsync(upload, kind, trail, result.Detail ?? "?");
                return Error.Validation(Texts.T("Файл містить шкідливий код і не може бути збережений."), InfectedCode);

            case ScanOutcome.TooComplex:
                // Never decided by WhenUnavailable: whoever hides malware behind ten thousand empty files makes such a file.
                metrics?.RecordScan("too-complex");
                if (throttle.Count("antivirus-limits") is { } count)
                {
                    LogTooComplex(kind, upload.Length, result.Detail ?? "?", count);
                }

                return Error.Validation(Texts.T("Файл не вдалося перевірити на шкідливий код: у ньому забагато вкладених файлів або даних. Надішліть потрібні файли окремо."), TooComplexCode);

            default:
                metrics?.RecordScan("unavailable");
                return await DecideUnscannedAsync(upload, kind, trail, result.Detail ?? "?");
        }
    }

    /// <summary>
    /// The refusal of a file that was not scanned.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NotNow()
        => new(UnavailableCode, Texts.T("Зараз не вдається перевірити файл на шкідливий код, тому його не збережено. Спробуйте ще раз за хвилину."), ErrorType.Unavailable) { RetryAfter = RetryAfter };

    /// <summary>
    /// Whose file it is: the account, else the invitation of a person without one, else the client's address.
    /// </summary>
    /// <returns>The key of the person's share, or <see langword="null"/> outside a request.</returns>
    private string? FindPerson()
        => requests.HttpContext is { } context
            ? (context.User.UserId ?? context.User.ExternalInvitationId)?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)
            : null;

    /// <summary>
    /// Logs and audits a file with malware, whether or not the client still waits.
    /// </summary>
    /// <param name="upload">The file.</param>
    /// <param name="kind">What was uploaded.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="signature">The name of the malware.</param>
    /// <returns>A task that completes when it is written.</returns>
    private async Task RecordMalwareAsync(FileUpload upload, string kind, AuditTrail trail, string signature)
    {
        var start = upload.Content.Position;
        var digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(upload.Content, CancellationToken.None));
        upload.Content.Position = start;
        LogMalware(kind, upload.Length, digest, signature);
        await AuditAsync(AuditActions.MalwareRefused, string.Create(CultureInfo.InvariantCulture, $"{kind}; {upload.Length} B; SHA-256 {digest}; {signature}"), trail);
    }

    /// <summary>
    /// Refuses a file that was not scanned, or lets it be stored when the operator chose so: audited first, so a file
    /// nobody scanned is never stored without a trace.
    /// </summary>
    /// <param name="upload">The file.</param>
    /// <param name="kind">What was uploaded.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="reason">Why it was not scanned.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> DecideUnscannedAsync(FileUpload upload, string kind, AuditTrail trail, string reason)
    {
        var settings = options.Value;
        var accepted = settings.WhenUnavailable is UnscannedUploads.Accept;
        if (throttle.Count(accepted ? "antivirus-accepted" : "antivirus-refused") is { } count)
        {
            LogUnscanned(settings.Host, settings.Port, reason, settings.WhenUnavailable, count);
        }

        if (accepted)
        {
            await AuditAsync(AuditActions.UploadNotScanned, string.Create(CultureInfo.InvariantCulture, $"{kind}; {upload.Length} B; {reason}"), trail);
            return null;
        }

        return NotNow();
    }

    /// <summary>
    /// Writes an entry in a scope of its own: the command that is refused saves nothing, and one that goes on keeps its
    /// own entries for its own save.
    /// </summary>
    /// <param name="action">The event.</param>
    /// <param name="details">The details, without the name of the file.</param>
    /// <param name="trail">The trail; the platform's when the request has no organization.</param>
    /// <returns>A task that completes when it is written.</returns>
    private async Task AuditAsync(string action, string details, AuditTrail trail)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var place = trail is AuditTrail.Organization ? organization.Current : null;
        DbContext database;
        if (place is null)
        {
            database = services.GetRequiredService<MasterDbContext>();
        }
        else
        {
            services.GetRequiredService<OrganizationContext>().Enter(place, organization.Access);
            database = services.GetRequiredService<OrganizationDbContext>();
        }

        services.GetRequiredService<IAuditLogger>().Add(action, details: details, trail: place is null ? AuditTrail.Platform : AuditTrail.Organization);
        using var timeout = new CancellationTokenSource(AuditTimeout, time);
        try
        {
            _ = await database.SaveChangesAsync(timeout.Token);
        }
        catch (OperationCanceledException exception)
        {
            // Told like every other timeout of the database: 503, never a request its client cancelled.
            throw new NpgsqlException("The audit entry of an upload was not written in time.", new TimeoutException(exception.Message, exception));
        }
    }

    /// <summary>
    /// Logs a refused file with malware.
    /// </summary>
    /// <param name="kind">What was uploaded.</param>
    /// <param name="size">Its size in bytes.</param>
    /// <param name="sha256">Its digest.</param>
    /// <param name="signature">The name of the malware.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused an upload with malware: {Kind}, {Size} bytes, SHA-256 {Sha256}, {Signature}")]
    private partial void LogMalware(string kind, long size, string sha256, string signature);

    /// <summary>
    /// Logs uploads refused for the share of their person.
    /// </summary>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "An upload got no turn: its person already has every scan of one person's share taken and a full line behind them ({Count} since the last line)")]
    private partial void LogOverShare(int count);

    /// <summary>
    /// Logs uploads the scanner gave up at one of its limits.
    /// </summary>
    /// <param name="kind">What was uploaded.</param>
    /// <param name="size">The size of the last one in bytes.</param>
    /// <param name="limit">The limit it met.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused an upload the malware scanner did not look through to its end: {Kind}, {Size} bytes, {Limit} ({Count} since the last line)")]
    private partial void LogTooComplex(string kind, long size, string limit, int count);

    /// <summary>
    /// Logs uploads the scanner did not scan.
    /// </summary>
    /// <param name="host">The host of the scanner.</param>
    /// <param name="port">Its port.</param>
    /// <param name="reason">Why the last one was not scanned.</param>
    /// <param name="decision">What becomes of them.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The malware scanner {Host}:{Port} did not scan an upload: {Reason} ({Decision}; {Count} since the last line)")]
    private partial void LogUnscanned(string host, int port, string reason, UnscannedUploads decision, int count);
}
