using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// Watches the pinned certificates of the SAML providers. A certificate that ended is refused, as it must be, and on that day
/// the sign-in through its provider stops for everybody; the date stood only on the provider's card (review R17-06). So the
/// readiness is degraded <see cref="Ahead"/> before the last certificate of a provider in use ends, and the log names the
/// provider once a day. The providers are read from the master at most once in <see cref="ReadingInterval"/> in every process.
/// </summary>
/// <param name="scopes">Opens a scope to read the master.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SamlCertificateWatch(IServiceScopeFactory scopes, TimeProvider time, ILogger<SamlCertificateWatch> logger)
{
    /// <summary>
    /// How long before the end of a provider's last certificate the warning begins.
    /// </summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromDays(30);

    /// <summary>
    /// How often the providers are read.
    /// </summary>
    internal static readonly TimeSpan ReadingInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a reading may take: well within the time the whole readiness has.
    /// </summary>
    private static readonly TimeSpan ReadingLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Guards what is remembered.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The providers found at the last reading.
    /// </summary>
    private IReadOnlyList<SamlCertificateEnd> _ending = [];

    /// <summary>
    /// When the providers were read last.
    /// </summary>
    private DateTimeOffset? _readAt;

    /// <summary>
    /// When the log named the providers last.
    /// </summary>
    private DateTimeOffset? _toldAt;

    /// <summary>
    /// Finds the providers in use whose sign-in is about to stop. A master that does not answer leaves what was known: the
    /// check of the databases tells of it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The providers, the nearest end first.</returns>
    public async Task<IReadOnlyList<SamlCertificateEnd>> FindAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (_readAt is { } read && now - read < ReadingInterval)
            {
                return _ending;
            }

            _readAt = now;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(ReadingLimit);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var providers = await db.Set<IdentityProvider>().AsNoTracking()
                .Where(static p => p.IsEnabled && p.Kind == IdentityProviderKind.Saml)
                .ToListAsync(limit.Token);
            IReadOnlyList<SamlCertificateEnd> ending = [.. providers.Select(p => EndOf(p, now)).OfType<SamlCertificateEnd>().OrderBy(static e => e.EndsAt)];
            bool tells;
            lock (_gate)
            {
                _ending = ending;
                tells = ending.Count > 0 && (_toldAt is not { } told || now - told >= TimeSpan.FromDays(1));
                _toldAt = tells ? now : _toldAt;
            }

            foreach (var end in tells ? ending : [])
            {
                LogEnding(logger, end.Provider, end.EndsAt.UtcDateTime);
            }

            return ending;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogUnread(logger, exception);
            lock (_gate)
            {
                return _ending;
            }
        }
    }

    /// <summary>
    /// The end of the sign-in through a provider, when it is near or past.
    /// </summary>
    /// <param name="provider">A SAML provider.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The end, or <see langword="null"/> while a certificate stays in force longer than <see cref="Ahead"/>.</returns>
    internal static SamlCertificateEnd? EndOf(IdentityProvider provider, DateTimeOffset now)
    {
        DateTimeOffset? last = null;
        foreach (var content in provider.ListSamlCertificates())
        {
            using var certificate = SamlCertificate.Find(content);
            if (certificate is null)
            {
                continue;
            }

            var end = new DateTimeOffset(certificate.NotAfter.ToUniversalTime());
            last = last is { } known && known > end ? known : end;
        }

        // A provider without a certificate that can be read lets nobody in already.
        var ends = last ?? now;
        return ends - now < Ahead ? new SamlCertificateEnd(provider.Name, ends) : null;
    }

    /// <summary>
    /// Logs a provider whose last certificate ends soon or has ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="endsAt">The end of its last certificate.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The last pinned SAML certificate of the sign-in provider {Provider} is in force until {EndsAt:yyyy-MM-dd HH:mm} UTC: from then on nobody signs in through it. Add the provider's new certificate beside it on /admin/sign-in-providers")]
    private static partial void LogEnding(ILogger logger, string provider, DateTime endsAt);

    /// <summary>
    /// Logs a reading that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The SAML providers could not be read to see whose certificates end soon; the readiness tells what was known")]
    private static partial void LogUnread(ILogger logger, Exception exception);
}
