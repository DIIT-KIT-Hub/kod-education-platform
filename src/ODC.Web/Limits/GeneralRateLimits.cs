using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Security;
using ODC.SharedKernel.Media;
using ODC.Web.Realtime;

namespace ODC.Web.Limits;

/// <summary>
/// The general limits of the API, after the sign-in is known: the requests one person has under way at once, the requests
/// that check passwords and codes, and all the others by the minute. They are asked in this order: a limit of time does not
/// give back what a later one refuses, a limit of requests at once does. So a client meets every limit of its own before the
/// networks around it count anything, the narrower network first: what one address sends past its own limit takes nothing
/// from its neighbours (review R4-C02).
/// </summary>
internal static class GeneralRateLimits
{
    /// <summary>
    /// How many times <see cref="RateLimitOptions.ApiAtOnce"/> may wait for a turn.
    /// </summary>
    private const int QueueFactor = 5;

    /// <summary>
    /// How many times a minute the tokens of a bucket come back.
    /// </summary>
    private const int ReplenishmentsPerMinute = 12;

    /// <summary>
    /// The expensive reads of one person that run at the same time.
    /// </summary>
    private const int ExpensiveAtOnce = 2;

    /// <summary>
    /// The expensive reads of one person that wait for a turn.
    /// </summary>
    private const int ExpensiveQueue = 20;

    /// <summary>
    /// The key of the requests a limiter does not count.
    /// </summary>
    private const string Uncounted = "";

    /// <summary>
    /// The step that renews a sign-in bound to its device.
    /// </summary>
    private const string Renewal = "renewal";

    /// <summary>
    /// The key under which a request remembers whose refresh cookie it carries (<see cref="RenewedSignInOf"/>).
    /// </summary>
    private static readonly object RenewedSignIn = new();

    /// <summary>
    /// The addresses that check passwords and codes.
    /// </summary>
    private static readonly PathString Auth = ApiRoutes.Root + "/auth";

    /// <summary>
    /// The security actions of a person's own account.
    /// </summary>
    private static readonly PathString Profile = ApiRoutes.Root + "/profile";

    /// <summary>
    /// Builds the limiter every request passes.
    /// </summary>
    /// <param name="limits">The limits.</param>
    /// <returns>The limiter.</returns>
    public static PartitionedRateLimiter<HttpContext> Create(RateLimitOptions limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return PartitionedRateLimiter.CreateChained(
        [
            PartitionedRateLimiter.Create<HttpContext, string>(context => ExpensiveAtOnceOf(context)),
            PartitionedRateLimiter.Create<HttpContext, string>(context => AtOnceOf(context, limits)),
            PartitionedRateLimiter.Create<HttpContext, string>(context => AccountOf(context, limits)),
            PartitionedRateLimiter.Create<HttpContext, string>(context => ActivationOf(context, limits)),
            PartitionedRateLimiter.Create<HttpContext, string>(context => ByMinuteOf(context, limits)),
            .. ClientAddress.WiderNetworks.OrderByDescending(static network => network.Prefix).SelectMany(network => new[]
            {
                PartitionedRateLimiter.Create<HttpContext, string>(context => WiderAccountOf(context, limits, network)),
                PartitionedRateLimiter.Create<HttpContext, string>(context => WiderActivationOf(context, limits, network)),
            }),
        ]);
    }

    /// <summary>
    /// A bucket of requests a minute that fills up again every few seconds, never all at once: a person who used it up goes
    /// on slower instead of waiting for the end of the minute and sending everything again.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="perMinute">The requests a minute.</param>
    /// <returns>The partition.</returns>
    public static RateLimitPartition<string> Bucket(string key, int perMinute)
        => RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = perMinute,
            TokensPerPeriod = Math.Max(1, perMinute / ReplenishmentsPerMinute),
            ReplenishmentPeriod = TimeSpan.FromMinutes(1d / ReplenishmentsPerMinute),
        });

    /// <summary>
    /// The limit of the expensive reads a person has under way at once.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> ExpensiveAtOnceOf(HttpContext context)
        => context.User.UserId is { } person && PolicyOf(context) == RateLimitPolicies.ExpensiveReads
            ? AtOnce(person.ToString(), ExpensiveAtOnce, ExpensiveQueue)
            : RateLimitPartition.GetNoLimiter(Uncounted);

    /// <summary>
    /// The limit of the API requests a person has under way at once: not the live connection, which stays open, nor a
    /// download, which lasts as long as the person's network needs.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> AtOnceOf(HttpContext context, RateLimitOptions limits)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase)
            || context.GetEndpoint()?.Metadata.GetMetadata<LongAnswerAttribute>() is not null)
        {
            return RateLimitPartition.GetNoLimiter(Uncounted);
        }

        return context.User.UserId is { } person
            ? AtOnce(person.ToString(), limits.ApiAtOnce, limits.ApiAtOnce * QueueFactor)
            : RateLimitPartition.GetNoLimiter(Uncounted);
    }

    /// <summary>
    /// The limit of the requests that check a password or a code: a signed-in person's own, else the client address's for each
    /// step of the sign-in.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> AccountOf(HttpContext context, RateLimitOptions limits)
    {
        if (StepOf(context) is not { } step)
        {
            return RateLimitPartition.GetNoLimiter(Uncounted);
        }

        if (context.User.UserId is { } person)
        {
            return AMinute(person.ToString(), limits.Account);
        }

        // A renewal that carries a refresh cookie of the cabinet is counted for that cookie at that address, not for the
        // address alone: the colleagues behind it keep renewing whatever a neighbour sends from it (reviews R1-D04, R4-D03).
        // Nor for the sign-in alone: whoever holds a copy of its cookie, replaced long ago or not, would use up what the
        // person's own browser needs (review R1-D03).
        if (step == Renewal && RenewedSignInOf(context) is { } signIn)
        {
            return AMinute($"{Renewal}:{signIn}:{ClientAddress.Key(context.Connection.RemoteIpAddress)}", limits.Account);
        }

        return AMinute($"{step}:{ClientAddress.Key(context.Connection.RemoteIpAddress)}", LimitOf(step, limits));
    }

    /// <summary>
    /// The limit of the same requests for a wider network of an IPv6 client that is not signed in (audit RATE-09).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="network">The width of the network and how many times the limit of one client it may take.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> WiderAccountOf(HttpContext context, RateLimitOptions limits, (int Prefix, int Factor) network)
    {
        if (context.User.UserId is not null || StepOf(context) is not { } step || (step == Renewal && RenewedSignInOf(context) is not null))
        {
            return RateLimitPartition.GetNoLimiter(Uncounted);
        }

        return ClientAddress.Network(context.Connection.RemoteIpAddress, network.Prefix) is { } key
            ? AMinute($"{step}:{key}", LimitOf(step, limits) * network.Factor)
            : RateLimitPartition.GetNoLimiter(Uncounted);
    }

    /// <summary>
    /// The limit of the activation (<see cref="RateLimitPolicies.Activation"/>) for one client. It stands here and not in a
    /// policy of the module, which would be asked only after the wider networks had counted the request (review R4-C02).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> ActivationOf(HttpContext context, RateLimitOptions limits)
        => PolicyOf(context) == RateLimitPolicies.Activation
            ? InActivationWindow(ClientAddress.Key(context.Connection.RemoteIpAddress), limits.Activation)
            : RateLimitPartition.GetNoLimiter(Uncounted);

    /// <summary>
    /// The limit of the activation for a wider network of an IPv6 client.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="network">The width of the network and how many times the limit of one client it may take.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> WiderActivationOf(HttpContext context, RateLimitOptions limits, (int Prefix, int Factor) network)
        => PolicyOf(context) == RateLimitPolicies.Activation && ClientAddress.Network(context.Connection.RemoteIpAddress, network.Prefix) is { } key
            ? InActivationWindow(key, limits.Activation * network.Factor)
            : RateLimitPartition.GetNoLimiter(Uncounted);

    /// <summary>
    /// The named policy of the endpoint a request goes to.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    private static string? PolicyOf(HttpContext context) => context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

    /// <summary>
    /// The limit of all the other requests of the API, and of the images, by the minute.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> ByMinuteOf(HttpContext context, RateLimitOptions limits)
    {
        // The identity system of an organization is counted by its connection: other tenants of its cloud share its address.
        var key = (context.User.UserId ?? context.User.ScimConnectionId)?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress);
        if (context.Request.Path.StartsWithSegments(MediaUrls.Root, StringComparison.OrdinalIgnoreCase))
        {
            return Bucket("media:" + key, limits.Media);
        }

        return context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) && StepOf(context) is null
            ? Bucket("api:" + key, limits.Api)
            : RateLimitPartition.GetNoLimiter(Uncounted);
    }

    /// <summary>
    /// The requests of one step an address that is not signed in may send in a minute. The renewals counted here are only
    /// those without a refresh cookie of the cabinet (<see cref="RenewedSignInOf"/>: the others are their cookies'), which
    /// a browser sends at most once after its sign-in ended; they have a limit of their own
    /// (<see cref="RateLimitOptions.AnonymousRenewals"/>), so a flood of them takes nothing from the sign-in of the office.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The limit.</returns>
    private static int LimitOf(string step, RateLimitOptions limits) => step == Renewal ? limits.AnonymousRenewals : limits.AnonymousAccount;

    /// <summary>
    /// The sign-in and the generation of the refresh cookie a request carries, read once per request. Only a value the
    /// cabinet itself encrypted for that cookie counts (<see cref="TokenCookies.Unprotect"/>), so nobody makes up a sign-in
    /// to be counted for; whether it still stands is the renewal's to say. No database is asked.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Both as a key, or <see langword="null"/> without such a cookie.</returns>
    private static string? RenewedSignInOf(HttpContext context)
    {
        if (context.Items.TryGetValue(RenewedSignIn, out var known))
        {
            return known as string;
        }

        string? signIn = null;
        if (context.Request.Cookies[JwtDefaults.RefreshTokenCookie] is { Length: > 0 } value
            && context.RequestServices?.GetService<TokenCookies>() is { } cookies
            && RefreshToken.TryParse(cookies.Unprotect(JwtDefaults.RefreshTokenCookie, value), out var id, out var generation))
        {
            signIn = $"{id}:{generation}";
        }

        context.Items[RenewedSignIn] = signIn;
        return signIn;
    }

    /// <summary>
    /// Which step of the sign-in a request belongs to: each has a limit of its own, so a flood of one keeps nobody from the
    /// others. Signing out is none: it checks nothing, and a sign-out that is refused leaves a session open on a shared
    /// computer (audit RATE-08).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The step, or <see langword="null"/> for a request that checks no password or code.</returns>
    private static string? StepOf(HttpContext context)
    {
        var path = context.Request.Path;

        // The one GET of the sign-in that checks something: a provider sends the browser back with it.
        if (HttpMethods.IsGet(context.Request.Method) && path.StartsWithSegments(Auth + "/sso/callback", StringComparison.OrdinalIgnoreCase))
        {
            return "sso";
        }

        if (!HttpMethods.IsPost(context.Request.Method) || path.StartsWithSegments(Auth + "/logout", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (path.StartsWithSegments(Auth, StringComparison.OrdinalIgnoreCase, out var rest))
        {
            return rest switch
            {
                _ when rest.StartsWithSegments("/login/passkey", StringComparison.OrdinalIgnoreCase) => "passkey",
                _ when rest.StartsWithSegments("/login", StringComparison.OrdinalIgnoreCase, out var second) => second.HasValue && second != "/" ? "code" : "password",
                _ when rest.StartsWithSegments("/session/renewal", StringComparison.OrdinalIgnoreCase) => Renewal,
                _ when rest.StartsWithSegments("/activation", StringComparison.OrdinalIgnoreCase) => "activation",
                _ when rest.StartsWithSegments("/sso", StringComparison.OrdinalIgnoreCase) => "sso",
                _ => "account",
            };
        }

        return path.StartsWithSegments(Profile, StringComparison.OrdinalIgnoreCase) ? "account" : null;
    }

    /// <summary>
    /// A number of requests under way at once with a line for the next ones.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="limit">The requests at once.</param>
    /// <param name="queue">The requests that wait.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> AtOnce(string key, int limit, int queue)
        => RateLimitPartition.GetConcurrencyLimiter(key, _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = limit,
            QueueLimit = queue,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        });

    /// <summary>
    /// A number of requests in the window of the activation.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="limit">The requests.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> InActivationWindow(string key, int limit)
        => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = RateLimitOptions.ActivationWindow });

    /// <summary>
    /// A number of requests in a minute.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="limit">The requests.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> AMinute(string key, int limit)
        => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
}
