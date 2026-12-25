using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The scheme <see cref="ApiKeyDefaults.AuthenticationScheme"/>: authenticates a request that presents an API key in
/// <c>Authorization: Bearer odc_pat_…</c>, by the key alone. Cookies are neither read nor written.
/// </summary>
/// <remarks>
/// <para>
/// Every refusal of a key answers the same 401 (unknown, wrong, ended, expired, an account blocked or changed since, an
/// organization that does not work), so nobody learns which it was. A right key is then held to the addresses of
/// <see cref="ApiKeySurface"/> and to its limit before anything of the application runs.
/// </para>
/// <para>
/// The identity carries the key's scopes but no permission: <c>OrganizationMiddleware</c> reads what the owner may do in the
/// key's organization and leaves of it what the scopes name (<see cref="ApiKeyDefaults.Narrow"/>).
/// </para>
/// </remarks>
/// <param name="options">The options of the scheme.</param>
/// <param name="logger">The loggers.</param>
/// <param name="encoder">The encoder.</param>
/// <param name="db">The master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="schema">Which organizations work.</param>
/// <param name="limits">The limits of the keys.</param>
/// <param name="throttle">Counts the refused keys, so guessing never fills the log.</param>
/// <param name="jwt">The issuer every identity of the cabinet names.</param>
/// <param name="time">The clock.</param>
internal sealed partial class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    MasterDbContext db,
    OrganizationRegistry registry,
    OrganizationSchema schema,
    ApiKeyLimits limits,
    LogThrottle throttle,
    IOptions<JwtOptions> jwt,
    TimeProvider time) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
    /// <summary>
    /// The code of the answer to a request for an address closed to the keys.
    /// </summary>
    public const string NotAllowedCode = "api_key_not_allowed";

    /// <summary>
    /// How often the last use of a key is written.
    /// </summary>
    public static readonly TimeSpan UsePeriod = TimeSpan.FromMinutes(5);

    /// <summary>
    /// What an unknown key is compared with: it takes as long as a known one and equals no secret.
    /// </summary>
    private static readonly byte[] NoHash = new byte[ApiKey.HashLength];

    /// <inheritdoc />
    public async Task<bool> HandleRequestAsync()
    {
        if (!IsForKeys())
        {
            return false;
        }

        var result = await HandleAuthenticateOnceAsync();
        if (!result.Succeeded)
        {
            if (limits.CountFailure(Context.Connection.RemoteIpAddress) is { } wait)
            {
                await RefuseManyAsync(wait);
            }
            else
            {
                await ChallengeAsync(properties: null);
            }

            return true;
        }

        if (!ApiKeySurface.Allows(Request.Method, Context.GetEndpoint()))
        {
            await ProblemAsync(StatusCodes.Status403Forbidden, NotAllowedCode, Texts.T("Ця адреса недоступна для ключів API. Перелік доступних адрес — у документації з інтеграцій."));
            return true;
        }

        if (Context.GetEndpoint()?.Metadata.GetMetadata<ApiKeyOnlyAttribute>() is { } only && !result.Principal.HasClaim(ApiKeyDefaults.ScopeClaim, only.Scope))
        {
            await ProblemAsync(StatusCodes.Status403Forbidden, NotAllowedCode, Texts.T("Цей ключ API створено без дозволу на читання через MCP. Створіть новий ключ із цим дозволом."));
            return true;
        }

        if (result.Principal.ApiKeyId is { } key && limits.CountRequest(key) is { } after)
        {
            await RefuseManyAsync(after);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IsForKeys())
        {
            return AuthenticateResult.NoResult();
        }

        var now = time.GetUtcNow();
        var presented = ApiKeyToken.Read(ApiKeyDefaults.ReadToken(Request));
        var id = presented?.Id ?? Guid.Empty;
        var found = await (from k in db.ApiKeys.AsNoTracking()
                           join u in db.Users.AsNoTracking() on k.UserId equals u.Id
                           where k.Id == id
                           select new { Key = k, User = u }).FirstOrDefaultAsync(Context.RequestAborted);
        var matches = CryptographicOperations.FixedTimeEquals(presented?.SecretHash ?? NoHash, found?.Key.SecretHash ?? NoHash);
        if (presented is null || found is null || !matches || !IsInForce(found.Key, found.User, now) || !await WorksAsync(found.Key.OrganizationId))
        {
            if (throttle.Count("api-key-refused") is { } count)
            {
                LogRefused(Logger, count);
            }

            return AuthenticateResult.Fail("The API key is not in force.");
        }

        await RecordUseAsync(found.Key, now);
        Activity.Current?.SetTag("odc.api_key.id", found.Key.Id.ToString());
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(IdentityOf(found.Key, found.User)), Scheme.Name));
    }

    /// <inheritdoc />
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        BearerChallenge.Write(Response, tokenRefused: true);
        return ProblemAsync(StatusCodes.Status401Unauthorized, "unauthenticated", Texts.T("Увійдіть, щоб продовжити."));
    }

    /// <inheritdoc />
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => ProblemAsync(StatusCodes.Status403Forbidden, "permission_required", Texts.T("У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."));

    /// <summary>
    /// Whether a key and its owner's account are as they were when the key was created: in force, an active account with a
    /// password, and no new security stamp since (a new password, a reset, ended sessions and a block all give one).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="user">The owner.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The result.</returns>
    private static bool IsInForce(ApiKey key, User user, DateTimeOffset now)
        => key.EndedAt is null
            && key.ExpiresAt > now
            && user is { IsActive: true, AwaitsActivation: false }
            && string.Equals(key.SecurityStamp, JwtTokenService.StampFingerprint(user.SecurityStamp), StringComparison.Ordinal);

    /// <summary>
    /// Logs the refused keys.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last such line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "An API key was refused; {Count} since the last such line")]
    private static partial void LogRefused(ILogger logger, int count);

    /// <summary>
    /// Logs a use that could not be written.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="key">The key.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The use of API key {Key} was not recorded")]
    private static partial void LogUseNotRecorded(ILogger logger, Guid key, Exception exception);

    /// <summary>
    /// Whether the request presents a key at an address that asks who the caller is.
    /// </summary>
    /// <returns>The result.</returns>
    private bool IsForKeys()
        => ApiKeyDefaults.IsPresented(Request)
            && Context.GetEndpoint() is { } endpoint
            && endpoint.Metadata.GetMetadata<WithoutSignInAttribute>() is null;

    /// <summary>
    /// Whether the organization of a key serves requests now.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The result.</returns>
    private async Task<bool> WorksAsync(Guid organizationId)
        => await registry.FindAsync(organizationId, Context.RequestAborted) is { } organization && schema.IsReady(organization);

    /// <summary>
    /// The identity of the owner acting through a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="user">The owner.</param>
    /// <returns>The identity.</returns>
    private ClaimsIdentity IdentityOf(ApiKey key, User user)
    {
        var issuer = jwt.Value.Issuer;
        List<(string Type, string Value)> claims =
        [
            (AppClaimTypes.Subject, user.Id.ToString()),
            (AppClaimTypes.FullName, user.FullName),
            (AppClaimTypes.ShortName, user.ShortName),
            (ApiKeyDefaults.KeyClaim, key.Id.ToString()),
            (ApiKeyDefaults.NameClaim, key.Name),
            (ApiKeyDefaults.OrganizationClaim, key.OrganizationId.ToString()),
            .. key.ListScopes().Select(static scope => (ApiKeyDefaults.ScopeClaim, scope)),
        ];
        if (user.Language is { Length: > 0 } language)
        {
            claims.Add((AppClaimTypes.Language, language));
        }

        if (user.PhotoId is { } photo)
        {
            claims.Add((AppClaimTypes.Photo, photo.ToString("N")));
        }

        return new ClaimsIdentity(
            claims.Select(c => new Claim(c.Type, c.Value, ClaimValueTypes.String, issuer, issuer)),
            ApiKeyDefaults.AuthenticationScheme,
            AppClaimTypes.FullName,
            roleType: null);
    }

    /// <summary>
    /// Writes the last use of a key, at most once in <see cref="UsePeriod"/>. A failure costs the mark, not the request.
    /// </summary>
    /// <param name="key">The key as it was read.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>A task.</returns>
    private async Task RecordUseAsync(ApiKey key, DateTimeOffset now)
    {
        var stale = now - UsePeriod;
        if (key.LastUsedAt > stale)
        {
            return;
        }

        var remote = Context.Connection.RemoteIpAddress;
        var address = (remote is { IsIPv4MappedToIPv6: true } ? remote.MapToIPv4() : remote)?.ToString();
        if (address?.Length > ApiKey.AddressMaxLength)
        {
            address = address[..ApiKey.AddressMaxLength];
        }

        try
        {
            await db.ApiKeys
                .Where(k => k.Id == key.Id && (k.LastUsedAt == null || k.LastUsedAt <= stale))
                .ExecuteUpdateAsync(s => s.SetProperty(static k => k.LastUsedAt, now).SetProperty(static k => k.LastUsedAddress, address), Context.RequestAborted);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogUseNotRecorded(Logger, key.Id, exception);
        }
    }

    /// <summary>
    /// Answers that there were too many requests.
    /// </summary>
    /// <param name="wait">When to try again.</param>
    /// <returns>A task.</returns>
    private Task RefuseManyAsync(TimeSpan wait)
    {
        RetryAfter.Write(Response, wait);
        return ProblemAsync(StatusCodes.Status429TooManyRequests, "too_many_requests", Texts.T("Забагато запитів. Спробуйте трохи пізніше."));
    }

    /// <summary>
    /// Answers with problem details.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="code">The code.</param>
    /// <param name="detail">The message.</param>
    /// <returns>A task.</returns>
    private Task ProblemAsync(int status, string code, string detail)
        => TypedResults.Problem(detail: detail, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code }).ExecuteAsync(Context);
}
