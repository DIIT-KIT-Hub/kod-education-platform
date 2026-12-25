using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.EnterInvitationCode;

/// <summary>
/// Handles <see cref="EnterInvitationCodeCommand"/>: the organization is found by the beginning of the code, the invitation by
/// the hash of the rest in its database. An unknown, ended, expired and used code answer alike and as slowly.
/// </summary>
/// <param name="scopes">Creates the scope of the organization.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Which organizations work.</param>
/// <param name="sessions">Begins the visit.</param>
/// <param name="throttle">Bounds the lines of the log.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EnterInvitationCodeHandler(
    IServiceScopeFactory scopes,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    ExternalSessions sessions,
    LogThrottle throttle,
    TimeProvider time,
    ILogger<EnterInvitationCodeHandler> logger) : IRequestHandler<EnterInvitationCodeCommand, Result<ExternalSession>>
{
    /// <summary>
    /// How long an answer takes at least: the document is loaded only for a right code.
    /// </summary>
    private static readonly TimeSpan MinimumDuration = TimeSpan.FromMilliseconds(400);

    /// <inheritdoc />
    public async Task<Result<ExternalSession>> HandleAsync(EnterInvitationCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var started = time.GetTimestamp();
        var session = await FindAsync(request.Code, cancellationToken);
        var remaining = MinimumDuration - time.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, time, cancellationToken);
        }

        if (session is not null)
        {
            return session;
        }

        if (throttle.Count("external-code") is { } count)
        {
            LogRefused(logger, count);
        }

        return ExternalDesk.Unknown();
    }

    /// <summary>
    /// Logs codes that open nothing.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Codes of invitations that open nothing were entered ({Count} since the last line)")]
    private static partial void LogRefused(ILogger logger, int count);

    /// <summary>
    /// Finds what a code opens.
    /// </summary>
    /// <param name="text">The code as it was typed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The visit, or <see langword="null"/>.</returns>
    private async Task<ExternalSession?> FindAsync(string text, CancellationToken cancellationToken)
    {
        var code = InvitationCode.Read(text);
        var organizations = await registry.GetAllAsync(cancellationToken);
        var named = code is null ? null : organizations.FirstOrDefault(o => o.IsActive && string.Equals(o.Code, code.OrganizationCode, StringComparison.OrdinalIgnoreCase));
        if (named is not null && !schema.IsReady(named))
        {
            // Its database is behind or down: "no invitation" would send the person away for good (503, try later).
            throw new OrganizationUnavailableException("The organization of an invitation is not ready.");
        }

        // A code of no organization asks some database too, so that the answer takes the same work.
        Guid? found = null;
        var hash = named is null ? InvitationCode.HashOfNothing : code!.Hash;
        if ((named ?? organizations.FirstOrDefault(schema.IsReady)) is not { } organization)
        {
            return null;
        }

        await OrganizationScopes.RunAsServerAsync(
            scopes,
            organization,
            async services => found = await services.GetRequiredService<ExternalDesk>().FindByCodeAsync(hash, cancellationToken));
        return found is { } invitation ? sessions.Begin(organization.Id, invitation, hash) : null;
    }
}
