using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Modules.Integrations.Scim.Connections.Persistence;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// The scheme <see cref="ScimDefaults.AuthenticationScheme"/>: authenticates a request of a provisioning connection by its token
/// alone. Every refusal of a token is the same 401 (unknown, wrong, expired, revoked, a suspended organization), and so is any
/// token at an address that is not one of SCIM. The identity names the connection and its organization: it has no account and
/// no permission.
/// </summary>
/// <param name="options">The options of the scheme.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The encoder.</param>
/// <param name="db">The master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">The schema the organizations' databases must have.</param>
/// <param name="limits">The limits of the connections.</param>
/// <param name="throttle">Keeps a line anybody can cause to one a minute.</param>
/// <param name="time">The clock.</param>
internal sealed partial class ScimAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    MasterDbContext db,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    ScimLimits limits,
    LogThrottle throttle,
    TimeProvider time) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
    /// <summary>
    /// How often the last use of a connection is written.
    /// </summary>
    public static readonly TimeSpan UsePeriod = TimeSpan.FromMinutes(5);

    /// <summary>
    /// What an unknown token is compared with: it takes as long as a known one and equals no secret.
    /// </summary>
    private static readonly byte[] NoHash = new byte[ScimConnection.HashLength];

    /// <inheritdoc />
    public async Task<bool> HandleRequestAsync()
    {
        if (!IsForConnections())
        {
            return false;
        }

        var result = await HandleAuthenticateOnceAsync();
        if (!result.Succeeded || result.Principal.ScimConnectionId is not { } connection)
        {
            if (limits.CountFailure(Context.Connection.RemoteIpAddress) is { } wait)
            {
                await RefuseAsync(TooMany(wait));
            }
            else
            {
                await ChallengeAsync(properties: null);
            }

            return true;
        }

        if (limits.CountRequest(connection) is { } after)
        {
            await RefuseAsync(TooMany(after));
            return true;
        }

        if (await CheckOrganizationAsync(result.Principal) is { } refusal)
        {
            await RefuseAsync(refusal);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IsForConnections())
        {
            return AuthenticateResult.NoResult();
        }

        var now = time.GetUtcNow();
        var presented = ScimToken.Read(ScimDefaults.ReadToken(Request));
        var id = presented?.Id ?? Guid.Empty;
        var found = await db.ScimConnections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, Context.RequestAborted);
        var matches = CryptographicOperations.FixedTimeEquals(presented?.SecretHash ?? NoHash, found?.TokenHash ?? NoHash);
        if (presented is null
            || found is not { EndedAt: null }
            || !matches
            || found.ExpiresAt <= now
            || !ScimDefaults.IsFor(Context)
            || await registry.FindAsync(found.OrganizationId, Context.RequestAborted) is not { IsActive: true })
        {
            if (throttle.Count("scim-token-refused") is { } count)
            {
                LogRefused(Logger, count);
            }

            return AuthenticateResult.Fail("The token of the connection is not in force.");
        }

        await RecordUseAsync(found, now);
        Activity.Current?.SetTag("odc.scim.connection.id", found.Id.ToString());
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(IdentityOf(found)), Scheme.Name));
    }

    /// <inheritdoc />
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        BearerChallenge.Write(Response, tokenRefused: true);
        return RefuseAsync(new Error("unauthenticated", Texts.T("Токен не діє."), ErrorType.Unauthorized));
    }

    /// <inheritdoc />
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => RefuseAsync(Error.Forbidden());

    /// <summary>
    /// The refusal of one request too many.
    /// </summary>
    /// <param name="wait">When to try again.</param>
    /// <returns>The error.</returns>
    private static Error TooMany(TimeSpan wait)
        => new("too_many_requests", Texts.T("Забагато запитів. Спробуйте трохи пізніше."), ErrorType.TooManyRequests) { RetryAfter = wait };

    /// <summary>
    /// The identity of a connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The identity: no subject, so nothing takes it for a person.</returns>
    private static ClaimsIdentity IdentityOf(ScimConnection connection)
        => new(
            [
                new Claim(AppClaimTypes.FullName, $"SCIM «{connection.Name}»"),
                new Claim(ScimDefaults.ConnectionClaim, connection.Id.ToString()),
                new Claim(ScimDefaults.NameClaim, connection.Name),
                new Claim(ScimDefaults.OrganizationClaim, connection.OrganizationId.ToString()),
            ],
            ScimDefaults.AuthenticationScheme,
            AppClaimTypes.FullName,
            roleType: null);

    /// <summary>
    /// Logs the refused tokens.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The token of a SCIM connection was refused; {Count} since the last such line")]
    private static partial void LogRefused(ILogger logger, int count);

    /// <summary>
    /// Logs a use that could not be written.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The connection.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The use of SCIM connection {Connection} was not recorded")]
    private static partial void LogUseNotRecorded(ILogger logger, Guid connection, Exception exception);

    /// <summary>
    /// Whether this scheme answers the request: an address of SCIM, or a token of a connection anywhere a sign-in is asked for.
    /// </summary>
    /// <returns>The result.</returns>
    private bool IsForConnections()
        => ScimDefaults.IsFor(Context)
            || (ScimDefaults.IsPresented(Request) && Context.GetEndpoint() is { } endpoint && endpoint.Metadata.GetMetadata<WithoutSignInAttribute>() is null);

    /// <summary>
    /// Whether the address is that of the connection's own organization and its database serves requests now.
    /// </summary>
    /// <param name="connection">The identity.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> CheckOrganizationAsync(ClaimsPrincipal connection)
    {
        var own = ScimDefaults.OrganizationOf(connection) is { } id ? await registry.FindAsync(id, Context.RequestAborted) : null;
        if (own is null || (Context.Items[OrganizationPathMiddleware.CodeItem] is string code && (await registry.FindByCodeAsync(code, Context.RequestAborted))?.Id != own.Id))
        {
            return Error.NotFound();
        }

        return schema.IsCurrent(own)
            ? null
            : new Error("organization_unavailable", Texts.T("База організації тимчасово недоступна. Спробуйте пізніше."), ErrorType.Unavailable);
    }

    /// <summary>
    /// Writes the last use of a connection, at most once in <see cref="UsePeriod"/>. A failure costs the mark, not the request.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>A task.</returns>
    private async Task RecordUseAsync(ScimConnection connection, DateTimeOffset now)
    {
        var stale = now - UsePeriod;
        if (connection.LastUsedAt > stale)
        {
            return;
        }

        try
        {
            await db.ScimConnections
                .Where(c => c.Id == connection.Id && (c.LastUsedAt == null || c.LastUsedAt <= stale))
                .ExecuteUpdateAsync(s => s.SetProperty(static c => c.LastUsedAt, now), Context.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogUseNotRecorded(Logger, connection.Id, exception);
        }
    }

    /// <summary>
    /// Refuses the request: in the protocol's form at an address of SCIM, with problem details anywhere else.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>A task.</returns>
    private Task RefuseAsync(Error error)
    {
        if (ScimDefaults.IsFor(Context))
        {
            return ScimAnswers.Refuse(Context, error).ExecuteAsync(Context);
        }

        if (error.RetryAfter is { } wait)
        {
            RetryAfter.Write(Response, wait);
        }

        var status = ScimAnswers.StatusOf(error);
        return TypedResults.Problem(detail: error.Message, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = error.Code }).ExecuteAsync(Context);
    }
}
