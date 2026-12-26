using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Modules.Documents.Contracts.Services;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The readiness of the signing (<c>/health/ready</c>): degraded while the IIT library for the national algorithms does
/// not start (its modules are not the checked release among the reasons) or has no CA certificates of the trust list —
/// every signature of a national algorithm is refused then —, while the signing library given to browsers is not the
/// checked release (browsers refuse to sign with it), and while a downloaded trust list with new CA certificates or
/// servers of providers waits for the operator's approval (signers of those authorities are refused until then; a list
/// the operator approved on another server becomes current here at the check). The first check starts the
/// library; the answer is kept for a minute so the probes never wait on the library's lock. Why it does not work is in
/// the log.
/// </summary>
/// <param name="national">The verifier of the national algorithms.</param>
/// <param name="library">The integrity of the browser's signing library.</param>
/// <param name="approval">The approval of downloaded trust lists.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SigningHealthCheck(
    INationalSignatures national,
    ISigningLibraryIntegrity library,
    ITrustListApproval approval,
    TimeProvider timeProvider,
    ILogger<SigningHealthCheck> logger) : IHealthCheck
{
    /// <summary>
    /// How long an answer is kept.
    /// </summary>
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Guards the kept answer.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The kept answer and when it was taken.
    /// </summary>
    private (NationalSignatureState State, DateTimeOffset At)? _last;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var state = await DescribeAsync(cancellationToken);
        if (!state.Ready)
        {
            return HealthCheckResult.Degraded("The verification of national signatures does not work.");
        }

        if (!(await Task.Run(library.Check, cancellationToken)).Intact)
        {
            return HealthCheckResult.Degraded("The signing library given to browsers is not the checked release.");
        }

        try
        {
            return await approval.GetPendingAsync(cancellationToken) is null
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Degraded("A downloaded trust list with new CA certificates or servers of providers waits for the operator's approval (trust-list).");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The approvals are in the master database: while it does not answer, its own check says so, and this one only
            // that it could not ask (an exception here is logged as an error of the check itself at every probe).
            return HealthCheckResult.Degraded("Whether a downloaded trust list waits for approval could not be asked.", exception);
        }
    }

    /// <summary>
    /// Logs that the verification of the national algorithms does not work.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="detail">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The server cannot verify signatures of the national algorithms: {Detail}")]
    private static partial void LogNotReady(ILogger logger, string detail);

    /// <summary>
    /// The state of the verifier, kept for a minute.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    private async Task<NationalSignatureState> DescribeAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_last is { } last && now - last.At < Keep)
            {
                return last.State;
            }
        }

        // On another thread: the first check starts the library, which takes seconds.
        var state = await Task.Run(() => national.DescribeAsync(cancellationToken), cancellationToken);
        if (!state.Ready)
        {
            LogNotReady(logger, state.Detail);
        }

        lock (_gate)
        {
            _last = (state, now);
        }

        return state;
    }
}
