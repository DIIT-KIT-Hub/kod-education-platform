using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Options;
using ODC.Modules.Identity.Auth.Activation.Persistence;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Activation.Services;

/// <summary>
/// Activates accounts created by administrators: the owner types the e-mail, receives a one-time code, enters it in the
/// same browser and chooses the first password (then enrolls the authenticator and uploads a photo through the usual
/// sign-in steps). Nobody but the owner ever knows the password.
/// </summary>
/// <remarks>
/// <para>
/// Security (OWASP Authentication and Forgot Password cheat sheets, NIST SP 800-63B-4): six digits from a CSPRNG, kept
/// encrypted, valid for <see cref="ActivationOptions.CodeLifetime"/>, single use, at most
/// <see cref="ActivationOptions.MaxFailedAttempts"/> wrong guesses per browser's request, a growing pause of the account
/// after every <see cref="ActivationOptions.MaxFailedAttemptsPerAccount"/> wrong codes wherever they were typed, a pause
/// between codes and hourly limits per network and per address, bound to the browser by an encrypted <c>HttpOnly</c>
/// cookie with a nonce of its own: the browser that enters the right code is the only one that may choose the password.
/// </para>
/// <para>
/// Every code check is reserved before the code is compared (review R1-V01): under an advisory lock of the address (the
/// one code requests take too), the check is counted on its request and, when the code can open the account, on the
/// account (with the pause or the long codes it starts) and committed; only then is the code compared, and a right code
/// gives the reservation back. However many requests of however many browsers guess at once, no more codes are compared
/// than the limits allow, and no guess goes uncounted because its save lost a race.
/// </para>
/// <para>
/// After <see cref="ActivationOptions.MaxFailedAttemptsInTotal"/> wrong codes the account is sent only long codes
/// (<see cref="LongCodeLength"/> characters of <see cref="LongCodeAlphabet"/>: 60 bits) and pauses no more (review
/// R1-N01): anyone who knows the address can type wrong codes, so a ceiling that blocked the account until an
/// administrator let a stranger lock the owner out in a few hours; a long code cannot be guessed, so brute force stays
/// impossible (review R1-T02) while the owner can always activate with the code from the mailbox.
/// </para>
/// <para>
/// The codes of an hour are budgeted per client network (<see cref="ActivationOptions.MaxCodesPerHour"/>) under a higher
/// ceiling per address (<see cref="ActivationOptions.MaxCodesPerAddressPerHour"/>, review R1-N01): a stranger who uses up
/// the codes of their own network never keeps the owner, from another network, from getting a code by e-mail, while the
/// mailbox still gets a bounded number of codes. Every new code replaces the older ones of the address, whichever
/// network asked: the owner always has the newest one in the mailbox. A stranger on as many networks as the ceiling
/// holds budgets (four by default) reaches it, and then no network, the owner's included, gets a new code for the rest
/// of the hour: an accepted residual risk (review R1-N01) that delays the activation and opens nothing.
/// </para>
/// <para>
/// Another browser asking for a code while the last one still stands (the pause between codes, or while it is open and
/// the budgets of the hour are used up) never gets a ticket to it (review R1-N01): it gets a request of its own
/// (<see cref="ActivationChallenge.ForOtherBrowser"/>, at most <see cref="ActivationOptions.MaxOtherBrowsersPerHour"/> per
/// network and <see cref="ActivationOptions.MaxOtherBrowsersPerAddressPerHour"/> per address an hour) with attempts of its
/// own, so it never uses up the attempts of the browser that asked. A code typed there is checked against the newest code
/// of the address — the owner may have asked from another browser, or a stranger may have asked first, and the owner has
/// the code either way: the owner's browser is never given a request the e-mailed code does not open (review R1-Q04).
/// Every wrong code counts toward the account, so the guesses stay bounded. The same browser asking again keeps its
/// request.
/// </para>
/// <para>
/// No account enumeration (review R1-V02): every valid address gets the same answers, the same limits and the same
/// minimum duration; a request for an address without an account waiting for activation is stored too, but no e-mail is
/// sent and no code can match it. A paused account behaves exactly like that (review R1-T04): no e-mail, codes that never
/// match, the same answers to wrong codes — also at the moment its pause begins. Nothing the owner does shows elsewhere:
/// a code entered (or an activation completed) ends what the code opens, not the requests that follow it, which answer
/// like any wrong code until the code's lifetime ends; the requests of an activated address stay until the cleanup, so
/// its limits do not start afresh; and every check of every address takes the same lock and the same statements, so
/// parallel checks of an account never answer otherwise than those of an address without one.
/// </para>
/// </remarks>
/// <param name="db">The database context.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="outbox">Sends the e-mails.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="options">The activation limits.</param>
/// <param name="dataProtection">Encrypts the codes and the cookie.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="lane">The passwords hashed at once.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AccountActivationService(
    MasterDbContext db,
    UserManager<User> userManager,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    IOptions<ActivationOptions> options,
    IDataProtectionProvider dataProtection,
    IAuditLogger audit,
    TimeProvider timeProvider,
    PasswordLane lane,
    ILogger<AccountActivationService> logger)
{
    /// <summary>
    /// The error code of a code that cannot be entered any more (expired, replaced, too many wrong guesses).
    /// </summary>
    public const string ExpiredCode = "activation_expired";

    /// <summary>
    /// The error code of a wrong code.
    /// </summary>
    public const string InvalidCode = "activation_invalid";

    /// <summary>
    /// The error code of a browser without an activation.
    /// </summary>
    public const string NoActivationCode = "no_activation";

    /// <summary>
    /// The length of a long code (sent after the ceiling of wrong codes): 60 bits.
    /// </summary>
    public const int LongCodeLength = 12;

    /// <summary>
    /// The letters of a long code: Crockford's base 32 (no I, L, O, U, so nothing is mistaken for a digit; typed I, L and
    /// O are read as 1, 1 and 0).
    /// </summary>
    public const string LongCodeAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>
    /// How long the cookie of an activation is valid.
    /// </summary>
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// How often a write of a check is tried again when another writer changed the same rows meanwhile.
    /// </summary>
    private const int MaxWriteAttempts = 5;

    /// <summary>
    /// Encrypts the codes stored in the database.
    /// </summary>
    private readonly IDataProtector _codeProtector = dataProtection.CreateProtector("ODC.Identity.ActivationCode.v1");

    /// <summary>
    /// Encrypts the cookie that binds an activation to a browser.
    /// </summary>
    private readonly ITimeLimitedDataProtector _ticketProtector = dataProtection.CreateProtector("ODC.Identity.ActivationTicket.v1").ToTimeLimitedDataProtector();

    /// <summary>
    /// Gets the limits.
    /// </summary>
    private ActivationOptions Limits => options.Value;

    /// <summary>
    /// The error of a browser without an activation (none begun, or its time is up).
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotStarted()
        => new(NoActivationCode, Texts.T("Активацію не розпочато або час на неї минув. Почніть знову."), ErrorType.NotFound);

    /// <summary>
    /// Requests a code for an address. Every valid address gets the same answer; only an active account waiting for
    /// activation receives an e-mail.
    /// </summary>
    /// <param name="email">The address typed by the user.</param>
    /// <param name="current">The activation this browser already holds (its cookie), if any.</param>
    /// <param name="source">The client's address (after the trusted proxies), or <see langword="null"/> when unknown: the
    /// codes of an hour are budgeted per network of it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cookie value and the state, or an error (invalid address, too many requests, no e-mail).</returns>
    public async Task<Result<ActivationStart>> StartAsync(string? email, ActivationFlow? current, string? source, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        var result = await IssueAsync(email, current, SourceOf(source), cancellationToken);
        await PadAsync(started, cancellationToken);
        return result;
    }

    /// <summary>
    /// Reads the activation of a browser from its cookie.
    /// </summary>
    /// <param name="ticket">The cookie value.</param>
    /// <returns>The activation, or <see langword="null"/> when there is none or it is not valid.</returns>
    public ActivationFlow? ReadTicket(string? ticket)
    {
        if (string.IsNullOrEmpty(ticket))
        {
            return null;
        }

        try
        {
            var parts = _ticketProtector.Unprotect(ticket).Split('|', 3);
            return parts.Length == 3 && Guid.TryParseExact(parts[0], "N", out var id) && parts[1].Length > 0
                ? new ActivationFlow(id, parts[1], parts[2])
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the state of an activation (after a reload of the page). The password step, and with it the account's
    /// address, is told only to the browser that entered the right code, and only while that step is really open; every
    /// other state repeats what this browser typed itself, so an address without an account answers alike.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state.</returns>
    public async Task<ActivationStatus> GetStatusAsync(ActivationFlow flow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var now = timeProvider.GetUtcNow();
        var challenge = await db.ActivationChallenges.AsNoTracking().FirstOrDefaultAsync(c => c.Id == flow.ChallengeId, cancellationToken);
        if (challenge is null)
        {
            return new ActivationStatus(ActivationStage.Expired, flow.Email, 0);
        }

        var stage = ActivationStage.Expired;
        var email = flow.Email;
        if (challenge.IsUsable(now, Limits.MaxFailedAttempts))
        {
            if (challenge.VerifiedAt is not null)
            {
                // Entered in this browser: the password step stays open (a newer code changes nothing) while the account
                // still waits for it at that address; in another browser: this one has nothing left to do.
                if (await FindPasswordStepAsync(flow, cancellationToken) is { } user)
                {
                    stage = ActivationStage.Password;
                    email = user.Email ?? flow.Email;
                }
            }
            else if (challenge.ForOtherBrowser || !await IsReplacedAsync(challenge, cancellationToken))
            {
                // A request of another browser follows the newest code, so a newer one does not end it. A code entered
                // elsewhere ends nothing a stranger could see either (review R1-V02).
                stage = ActivationStage.Code;
            }
        }

        return new ActivationStatus(stage, email, ResendAfter(challenge.CreatedAt, now));
    }

    /// <summary>
    /// Checks a code. A wrong code counts toward the limit of its request; the right one opens the password step.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="code">The code typed by the user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or an error (<see cref="InvalidCode"/>, <see cref="ExpiredCode"/>).</returns>
    public async Task<Result<ActivatedAccount>> VerifyAsync(ActivationFlow flow, string? code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);

        // A request without an account does less work: the same minimum duration hides which addresses have one.
        var started = timeProvider.GetTimestamp();
        var result = await CheckCodeAsync(flow, code, cancellationToken);
        await PadAsync(started, cancellationToken);
        return result;
    }

    /// <summary>
    /// Sets the first password of the account whose code was entered and ends the activation.
    /// </summary>
    /// <remarks>
    /// Review R1-W04-1: the password went through Identity's own save, outside the lock of the address, on the account
    /// as the request had read it before the validators (which ask the breached-password service), and the requests
    /// were closed and the activation audited by two more saves — a request cut off in between left an activated account
    /// with its requests open and no entry in the trail. Now the validators run first, and then one transaction holds the
    /// lock of the address and the account's row, reads the request and the account again, decides on them as they are,
    /// and writes the password, the closed requests and the audit entry in one save.
    /// </remarks>
    /// <param name="flow">The activation.</param>
    /// <param name="password">The new password (checked by the password policy).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The activated user, or an error.</returns>
    public async Task<Result<User>> CompleteAsync(ActivationFlow flow, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var candidate = await FindPasswordStepAsync(flow, cancellationToken);
        if (candidate is null)
        {
            return Expired();
        }

        // The owner proved the address; the password goes through every validator (length, breached passwords) before
        // anything is locked.
        password ??= string.Empty;
        var errors = new List<IdentityError>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var validated = await validator.ValidateAsync(userManager, candidate, password);
            errors.AddRange(validated.Errors);
        }

        if (errors.Count > 0)
        {
            return Error.Validation(string.Join(" ", errors.Select(static e => e.Description)), "identity");
        }

        using var turn = await lane.EnterAsync(cancellationToken);
        return turn is null
            ? PasswordLane.Busy()
            : await ModelRules.InTransactionAsync(db, ct => SetPasswordAsync(flow, password, ct), cancellationToken);
    }

    /// <summary>
    /// Computes the stored form of an address: the hex SHA-256 of the normalized address.
    /// </summary>
    /// <param name="normalizedEmail">The address as Identity normalizes it (<c>UserManager.NormalizeEmail</c>), so every
    /// spelling that finds the same account shares its limits (review R1-T03).</param>
    /// <returns>The hash.</returns>
    internal static string HashEmail(string normalizedEmail)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));

    /// <summary>
    /// Computes the stored form of a client's network: the hex SHA-256 of its key (an IPv4 address or an IPv6 /48, the most
    /// one subscriber is given), so the budgets of a network hold for every address of it and no address is stored. By the
    /// /64 one subscriber had thousands of budgets and reached the ceiling of an address alone (audit RATE-09); neighbours
    /// of one /48 share a budget only for the very same e-mail address.
    /// </summary>
    /// <param name="source">The client's address, or <see langword="null"/> when unknown.</param>
    /// <returns>The hash.</returns>
    internal static string SourceOf(string? source)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("odc-activation-source:" + ClientAddress.SubscriberKey(source))));

    /// <summary>
    /// Tells why a code check of an account compares no code (review R1-W04-3), for the audit trail: the person's answer
    /// is the same whatever the reason (review R1-T04).
    /// </summary>
    /// <param name="user">The account the code was sent for.</param>
    /// <param name="sent">The request whose code would be compared.</param>
    /// <param name="holdsAddress">Whether the account still holds the request's address.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The reason in Ukrainian (audit details are not translated), or <see langword="null"/> when the code is
    /// compared.</returns>
    private static string? WhyNotCompared(User user, ActivationChallenge sent, bool holdsAddress, DateTimeOffset now)
    {
        if (!user.IsActive)
        {
            return "обліковий запис заблоковано";
        }

        if (!user.AwaitsActivation)
        {
            return "обліковий запис уже активовано";
        }

        if (user.IsActivationPaused(now))
        {
            return string.Create(CultureInfo.InvariantCulture, $"пауза до {user.ActivationPausedUntil:O}");
        }

        if (!sent.CanMatch(now))
        {
            return "код уже використано або замінено";
        }

        return holdsAddress ? null : "адресу облікового запису змінено";
    }

    /// <summary>
    /// Computes the stored form of a browser's nonce: the hex SHA-256 of it.
    /// </summary>
    /// <param name="flow">The activation of the browser.</param>
    /// <returns>The hash.</returns>
    private static string BrowserOf(ActivationFlow flow)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("odc-activation-browser:" + flow.Nonce)));

    /// <summary>
    /// The error of a code that can no longer be entered.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Expired()
        => Error.Validation(Texts.T("Код застарів або його вже використано. Надішліть новий код."), ExpiredCode);

    /// <summary>
    /// Describes the account whose code was entered.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The account.</returns>
    private static ActivatedAccount Activated(User user)
        => new(user.Email ?? string.Empty, user.FirstName, user.TwoFactorEnabled, user.PhotoId is not null);

    /// <summary>
    /// Logs a code request for an address without an account waiting for activation (the address is not logged).
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "An activation code was requested for an address without an account waiting for activation; no e-mail was sent")]
    private static partial void LogNotEligible(ILogger logger);

    /// <summary>
    /// Logs a code request for an account whose activation is paused (the address is not logged).
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "An activation code was requested for an account whose activation is paused after too many wrong codes; no e-mail was sent")]
    private static partial void LogPaused(ILogger logger);

    /// <summary>
    /// The error of an address that asked for too many codes.
    /// </summary>
    /// <param name="seconds">When the hour has room again.</param>
    /// <returns>The error.</returns>
    private static Error TooManyCodes(int seconds)
        => new(SignInFlow.TooManyCodesCode, Texts.T("Забагато запитів коду для цієї адреси. Спробуйте пізніше."), ErrorType.TooManyRequests) { RetryAfter = TimeSpan.FromSeconds(seconds) };

    /// <summary>
    /// Creates a code: six random digits, or, after the ceiling of wrong codes, <see cref="LongCodeLength"/> random
    /// letters of <see cref="LongCodeAlphabet"/>.
    /// </summary>
    /// <param name="longCode">Whether the code is long.</param>
    /// <returns>The code as stored (without separators).</returns>
    private static string NewCode(bool longCode)
        => longCode
            ? new string(RandomNumberGenerator.GetItems<char>(LongCodeAlphabet, LongCodeLength))
            : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats a code for the e-mail: a long code in groups of four (<c>ABCD-EFGH-JKMN</c>), six digits as they are.
    /// </summary>
    /// <param name="code">The code as stored.</param>
    /// <returns>The code to show.</returns>
    private static string FormatCode(string code)
        => code.Length == LongCodeLength ? string.Join('-', code.Chunk(4).Select(static part => new string(part))) : code;

    /// <summary>
    /// Reads a typed code the way it was stored: a long code in upper case without separators (I and L read as 1, O as
    /// 0), six digits without anything else.
    /// </summary>
    /// <param name="typed">The code typed by the user.</param>
    /// <param name="longCode">Whether the stored code is long.</param>
    /// <returns>The code to compare.</returns>
    private static string ReadCode(string? typed, bool longCode)
    {
        if (!longCode)
        {
            return new string((typed ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        }

        return new string((typed ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(ReadLetter).ToArray());
    }

    /// <summary>
    /// Reads one letter of a long code: upper case, and the letters the alphabet leaves out as the digits they look like.
    /// </summary>
    /// <param name="letter">The typed letter or digit.</param>
    /// <returns>The letter as stored.</returns>
    private static char ReadLetter(char letter)
        => char.ToUpperInvariant(letter) switch
        {
            'I' or 'L' => '1',
            'O' => '0',
            var other => other,
        };

    /// <summary>
    /// Computes the seconds until a code requested at a moment leaves the hour's count.
    /// </summary>
    /// <param name="requestedAt">The moment of the request.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The seconds (0 — now).</returns>
    private static int HourLeft(DateTimeOffset requestedAt, DateTimeOffset now)
        => Math.Max(0, (int)Math.Ceiling((requestedAt.AddHours(1) - now).TotalSeconds));

    /// <summary>
    /// The answer to a code that did not open the password step: wrong while the request has attempts left, else expired.
    /// The same for every address, also at the moment a pause begins (review R1-T04).
    /// </summary>
    /// <param name="failedAttempts">The checks counted on the request.</param>
    /// <returns>The error.</returns>
    private Error WrongCode(int failedAttempts)
    {
        var left = Limits.MaxFailedAttempts - failedAttempts;
        return left <= 0
            ? Expired()
            : Error.Validation(Texts.T("Код неправильний. Залишилось спроб: {0}.", left), InvalidCode);
    }

    /// <summary>
    /// Waits until the request took at least <see cref="ActivationOptions.MinimumRequestDuration"/>, so the work an account
    /// adds cannot be timed.
    /// </summary>
    /// <param name="started">The timestamp of the request's start.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task PadAsync(long started, CancellationToken cancellationToken)
    {
        var remaining = Limits.MinimumRequestDuration - timeProvider.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, timeProvider, cancellationToken);
        }
    }

    /// <summary>
    /// Checks a code (review R1-V01): the check is reserved and committed first, under the lock of the address
    /// (<see cref="ReserveAsync"/>), then the code is compared, and a right code gives the reservation back and opens the
    /// password step for this browser only (<see cref="AcceptAsync"/>). A request of another browser is checked against
    /// the newest code of the address, which the right code then ends for every other browser.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="code">The code typed by the user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or an error.</returns>
    private async Task<Result<ActivatedAccount>> CheckCodeAsync(ActivationFlow flow, string? code, CancellationToken cancellationToken)
    {
        // Once the check is counted it is compared and audited whether or not the client still waits (review R1-C01).
        cancellationToken.ThrowIfCancellationRequested();
        CodeCheck? check = null;
        for (var attempt = 0; attempt < MaxWriteAttempts && check is null; attempt++)
        {
            try
            {
                check = await ModelRules.InTransactionAsync(db, ct => ReserveAsync(flow, ct), CancellationToken.None);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another writer (not a check: those wait for the lock) changed the account meanwhile. Nothing was compared
                // yet, so the reservation is simply made again on fresh rows.
                Forget();
            }
        }

        if (check is null)
        {
            return Expired();
        }

        if (check.Answer is { } answer)
        {
            return answer;
        }

        if (check.Compares && Matches(check.ProtectedCode, code, check.LongOnly))
        {
            return await AcceptAsync(flow, check);
        }

        if (check.User is { } user)
        {
            await AuditFailureAsync(user, check, CancellationToken.None);
        }

        return WrongCode(check.FailedAttempts);
    }

    /// <summary>
    /// Reserves a code check inside a transaction that holds the lock of the address: counts it on the request and, when
    /// the code can open the account, on the account (starting the pause or the long codes), and saves it. A paused account,
    /// an address without an account and a code that can no longer match are counted on the request only and compared
    /// with nothing, like an address without an account (review R1-T04).
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reservation, or the final answer.</returns>
    private async Task<CodeCheck> ReserveAsync(ActivationFlow flow, CancellationToken cancellationToken)
    {
        Forget();
        var emailHash = await db.ActivationChallenges.Where(c => c.Id == flow.ChallengeId).Select(static c => c.EmailHash).FirstOrDefaultAsync(cancellationToken);
        if (emailHash is null)
        {
            return CodeCheck.Final(Expired());
        }

        await LockAddressAsync(emailHash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var challenge = await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == flow.ChallengeId, cancellationToken);
        if (challenge is null || !challenge.IsUsable(now, Limits.MaxFailedAttempts))
        {
            return CodeCheck.Final(Expired());
        }

        if (challenge.VerifiedAt is not null)
        {
            // Entered before by this browser (the page was reloaded): the password step is still open; by another one:
            // never.
            var verified = challenge.UserId is { } verifiedId ? await userManager.FindByIdAsync(verifiedId.ToString()) : null;
            return CodeCheck.Final(challenge.IsVerifiedBy(BrowserOf(flow)) && verified is { IsActive: true, AwaitsActivation: true } && HoldsAddress(verified, challenge.EmailHash) ? Activated(verified) : Expired());
        }

        // The code this request is checked against: its own, while no newer one replaced it; for a request of another
        // browser, the newest code of the address while it stands (whether or not someone entered it: review R1-V02).
        var sent = challenge.ForOtherBrowser ? await NewestCodeAsync(challenge.EmailHash, cancellationToken) : challenge;
        if (sent is null || (challenge.ForOtherBrowser ? !sent.Stands(now, Limits.CodeLifetime) : await IsReplacedAsync(challenge, cancellationToken)))
        {
            return CodeCheck.Final(Expired());
        }

        var user = sent.UserId is { } userId ? await userManager.FindByIdAsync(userId.ToString()) : null;
        var skipped = user is null ? null : WhyNotCompared(user, sent, HoldsAddress(user, sent.EmailHash), now);
        var compares = user is not null && skipped is null;
        var longOnly = user?.LongActivationCodes ?? false;
        challenge.RecordFailure();
        var outcome = ActivationFailureOutcome.Counted;
        if (compares)
        {
            outcome = user!.RecordActivationFailure(now, Limits.MaxFailedAttemptsPerAccount, Limits.MaxFailedAttemptsInTotal, Limits.FirstAccountPause, Limits.LongestAccountPause);

            // A new concurrency stamp: a write of the account by anything else meanwhile fails instead of losing the count.
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
        }

        await db.SaveChangesAsync(cancellationToken);
        return new CodeCheck(null, emailHash, challenge.Id, sent.Id, sent.ProtectedCode, user, compares, longOnly, outcome, challenge.FailedAttempts, skipped);
    }

    /// <summary>
    /// Accepts a right code: under the lock of the address again, gives the reserved check back and opens the password step
    /// for this browser. A code another request of this browser entered meanwhile opens the same step and gives the
    /// reservation back too (review R1-W04-2); one another browser entered opens nothing (the reservation stays counted).
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="check">The reservation of the check.</param>
    /// <returns>The account, or an error.</returns>
    private async Task<Result<ActivatedAccount>> AcceptAsync(ActivationFlow flow, CodeCheck check)
    {
        for (var attempt = 0; attempt < MaxWriteAttempts; attempt++)
        {
            try
            {
                // Not the request's token: the code was right, a cancelled request must not leave the check counted.
                return await ModelRules.InTransactionAsync(db, ct => AcceptInTransactionAsync(flow, check, ct), CancellationToken.None);
            }
            catch (DbUpdateConcurrencyException)
            {
                Forget();
            }
        }

        return Expired();
    }

    /// <summary>
    /// The write of <see cref="AcceptAsync"/> inside its transaction.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="check">The reservation of the check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or an error.</returns>
    private async Task<Result<ActivatedAccount>> AcceptInTransactionAsync(ActivationFlow flow, CodeCheck check, CancellationToken cancellationToken)
    {
        Forget();
        await LockAddressAsync(check.EmailHash!, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var challenge = await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == check.ChallengeId, cancellationToken);
        var sent = check.SentId == check.ChallengeId ? challenge : await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == check.SentId, cancellationToken);
        var user = await userManager.FindByIdAsync(check.User!.Id.ToString());
        if (challenge is { VerifiedAt: not null } && challenge.IsVerifiedBy(BrowserOf(flow)) && challenge.IsUsable(now, Limits.MaxFailedAttempts)
            && user is { IsActive: true, AwaitsActivation: true } && HoldsAddress(user, challenge.EmailHash))
        {
            // Review R1-W04-2: a parallel request of this very browser (a double submit, a second tab) entered the same
            // right code first. This one is the same owner with the same code: it gives its reservation back and opens
            // the same password step, instead of answering "expired" and leaving a right code counted as a wrong one.
            challenge.ReleaseFailure();
            user.ReleaseActivationFailure(check.Outcome);
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            await db.SaveChangesAsync(cancellationToken);
            return Activated(user);
        }

        if (challenge is not { VerifiedAt: null } || sent is null || !sent.CanMatch(now) || user is not { IsActive: true, AwaitsActivation: true } || !HoldsAddress(user, sent.EmailHash))
        {
            return Expired();
        }

        challenge.ReleaseFailure();
        user.ReleaseActivationFailure(check.Outcome);
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        challenge.MarkVerified(now, now + Limits.PasswordStepLifetime, BrowserOf(flow), user.Id);
        if (sent != challenge)
        {
            // Entered in another browser's request: the code opens nothing more, for the browser that asked for it either.
            sent.EndCode(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Activated(user);
    }

    /// <summary>
    /// Finds the account whose password step this browser holds: a request this browser verified, still usable, of an
    /// active account awaiting activation that still holds the request's address.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <see langword="null"/> when the password step is not open.</returns>
    private async Task<User?> FindPasswordStepAsync(ActivationFlow flow, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var challenge = await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == flow.ChallengeId, cancellationToken);
        if (challenge is not { VerifiedAt: not null, UserId: { } userId } || !challenge.IsVerifiedBy(BrowserOf(flow)) || !challenge.IsUsable(now, Limits.MaxFailedAttempts))
        {
            return null;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is { IsActive: true, AwaitsActivation: true } && HoldsAddress(user, challenge.EmailHash) ? user : null;
    }

    /// <summary>
    /// The write of <see cref="CompleteAsync"/> inside its transaction (review R1-W04-1): under the lock of the address
    /// (code requests and checks take it too) and of the account's row (a change of the account elsewhere — its address,
    /// a block — waits for this one or is seen by it), reads the password step again and, while it is still open, sets
    /// the validated password, confirms the address, closes every request of the address and audits the activation, all
    /// in one save.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="password">The password, already validated.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The activated user, or an error.</returns>
    private async Task<Result<User>> SetPasswordAsync(ActivationFlow flow, string password, CancellationToken cancellationToken)
    {
        Forget();
        audit.Discard();
        var request = await db.ActivationChallenges.AsNoTracking()
            .Where(c => c.Id == flow.ChallengeId)
            .Select(static c => new { c.EmailHash, c.UserId })
            .FirstOrDefaultAsync(cancellationToken);
        if (request is not { UserId: { } userId })
        {
            return Expired();
        }

        await LockAddressAsync(request.EmailHash, cancellationToken);
        await LockAccountAsync(userId, cancellationToken);
        var user = await FindPasswordStepAsync(flow, cancellationToken);
        if (user is null)
        {
            return Expired();
        }

        var now = timeProvider.GetUtcNow();
        user.EmailConfirmed = true;
        user.ResetActivationFailures();

        // The mailbox was just proved: the new authenticator needs no second code (audit AUTH-02).
        user.ForgetAuthenticatorReset();
        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, password);

        // The requests of the address are closed, not deleted (review R1-V02): deleting them would give the address fresh
        // limits at once, which tells a stranger that it belongs to an account that was just activated. They go with the
        // cleanup, a day after they were made, like every other address's.
        foreach (var closed in await db.ActivationChallenges.Where(c => c.EmailHash == request.EmailHash).ToListAsync(cancellationToken))
        {
            closed.Close(now);
        }

        // One save: the password with a new security stamp (as Identity's AddPasswordAsync gives it), the closed requests
        // and the entry of the activation.
        audit.AddFor(AuditActions.AccountActivated, user.Id, user.FullName);
        var saved = await userManager.UpdateSecurityStampAsync(user);
        return saved.Succeeded
            ? user
            : Error.Validation(string.Join(" ", saved.Errors.Select(static e => e.Description)), "identity");
    }

    /// <summary>
    /// Takes the transaction's lock of an account's row, so a change of the account elsewhere waits until the
    /// transaction ends (PostgreSQL; other providers run without it).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task LockAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM users WHERE id = {userId} FOR UPDATE", cancellationToken);
        }
    }

    /// <summary>
    /// Determines whether the address a request was made for is still the account's (review R1-W01): a change of the
    /// e-mail closes the requests of the former address (<c>ActivationRequests</c>), and every step checks the binding
    /// again, so a code e-mailed to an address the account no longer has opens nothing even when it raced the change.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="emailHash">The stored form of the request's address.</param>
    /// <returns><see langword="true"/> when the account still has that address.</returns>
    private bool HoldsAddress(User user, string emailHash)
        => (user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email)) is { } stored && string.Equals(HashEmail(stored), emailHash, StringComparison.Ordinal);

    /// <summary>
    /// Forgets the requests and accounts this context tracks, so the next read sees the rows as the database holds them
    /// (another request may have changed them since).
    /// </summary>
    private void Forget()
    {
        var tracked = db.ChangeTracker.Entries<ActivationChallenge>().Cast<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry>()
            .Concat(db.ChangeTracker.Entries<User>())
            .ToList();
        foreach (var entry in tracked)
        {
            entry.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Takes the transaction's advisory lock of an address: code requests and code checks of one address run one at a
    /// time (PostgreSQL; other providers run without it).
    /// </summary>
    /// <param name="emailHash">The stored form of the address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private Task LockAddressAsync(string emailHash, CancellationToken cancellationToken) => ActivationRequests.LockAsync(db, emailHash, cancellationToken);

    /// <summary>
    /// Creates a code request (or reuses the last one during the pause) and sends the code to an eligible account.
    /// </summary>
    /// <param name="email">The address typed by the user.</param>
    /// <param name="current">The activation this browser already holds, if any.</param>
    /// <param name="source">The stored form of the client's network.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cookie value and the state, or an error.</returns>
    private async Task<Result<ActivationStart>> IssueAsync(string? email, ActivationFlow? current, string source, CancellationToken cancellationToken)
    {
        var normalized = EmailAddress.Normalize(email);
        if (normalized is null)
        {
            return Error.Validation(EmailAddress.Refusal(email));
        }

        if (!outbox.IsEnabled)
        {
            return new Error(EmailOptions.UnavailableCode, Texts.T("Надсилання листів не налаштовано, тому активація зараз недоступна. Зверніться до адміністратора."), ErrorType.Unavailable);
        }

        var hash = HashEmail(userManager.NormalizeEmail(normalized));
        var issued = await ModelRules.InTransactionAsync(db, ct => IssueInTransactionAsync(hash, normalized, current, source, ct), cancellationToken);
        if (issued.Recipient is { } user)
        {
            await audit.WriteAsync(AuditActions.ActivationCodeSent, user.Id, user.FullName, null, cancellationToken);
        }
        else if (issued.Result.IsSuccess && issued.Created)
        {
            LogNotEligible(logger);
        }

        return issued.Result;
    }

    /// <summary>
    /// Decides inside a transaction whether a new code goes out. Requests of one address wait for each other (an advisory
    /// lock on PostgreSQL), so parallel requests cannot pass the pause or the hourly limits together. The e-mail with the
    /// code is written into the outbox by the same save.
    /// </summary>
    /// <param name="hash">The stored form of the address.</param>
    /// <param name="normalized">The normalized address.</param>
    /// <param name="current">The activation this browser already holds, if any.</param>
    /// <param name="source">The stored form of the client's network.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, whether a request was stored and the account the code goes to.</returns>
    private async Task<(Result<ActivationStart> Result, bool Created, User? Recipient)> IssueInTransactionAsync(string hash, string normalized, ActivationFlow? current, string source, CancellationToken cancellationToken)
    {
        // An attempt the execution strategy repeats starts from nothing the failed one left in the unit of work: its
        // request and its e-mail would go out besides the new ones (the same shape as review R2-Z02).
        Forget();
        outbox.Discard();
        await LockAddressAsync(hash, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var hourAgo = now.AddHours(-1);
        var recent = await db.ActivationChallenges
            .Where(c => c.EmailHash == hash && c.CreatedAt > hourAgo)
            .OrderByDescending(static c => c.CreatedAt)
            .Select(static c => new { c.Id, c.CreatedAt, c.ExpiresAt, c.VerifiedAt, c.VerifiedBrowser, c.ForOtherBrowser, c.FailedAttempts, c.Source })
            .ToListAsync(cancellationToken);
        var codes = recent.Where(static c => !c.ForOtherBrowser).ToList();
        var ownCodes = codes.Where(c => c.Source == source).ToList();
        var others = recent.Where(static c => c.ForOtherBrowser).ToList();

        // The codes of the hour: this network's budget and the address's ceiling (review R1-N01). A stranger who used up
        // the budget of their network keeps nobody else from getting a code.
        var sourceFull = ownCodes.Count >= Limits.MaxCodesPerHour;
        var addressFull = codes.Count >= Limits.MaxCodesPerAddressPerHour;
        var used = sourceFull || addressFull;
        var hourLeft = Math.Max(
            sourceFull ? HourLeft(ownCodes[Limits.MaxCodesPerHour - 1].CreatedAt, now) : 0,
            addressFull ? HourLeft(codes[Limits.MaxCodesPerAddressPerHour - 1].CreatedAt, now) : 0);

        // During the pause the last code stays: it still works and no new e-mail goes out. So does a code that stands once
        // this network or the address used up the codes of the hour: a browser that did not ask for it still gets a
        // request that code opens. Whether the owner entered it meanwhile does not show (review R1-V02).
        var latest = codes.Count > 0 ? codes[0] : null;
        var stands = latest is not null && latest.CreatedAt + Limits.CodeLifetime > now;
        if (stands && (latest!.CreatedAt + Limits.ResendInterval > now || used))
        {
            var resendAfter = Math.Max(ResendAfter(latest.CreatedAt, now), hourLeft);

            // The same browser keeps its request (and its nonce): the one of the code, or its own one, while usable; a
            // request this very browser verified keeps its password step (only that browser can tell).
            if (current is not null && recent.FirstOrDefault(c => c.Id == current.ChallengeId) is { } mine && mine.ExpiresAt > now)
            {
                if (mine.VerifiedAt is not null && mine.VerifiedBrowser == BrowserOf(current))
                {
                    return (Started(mine.Id, normalized, ActivationStage.Password, resendAfter, current.Nonce), false, null);
                }

                if (mine.VerifiedAt is null && (mine.Id == latest.Id || (mine.ForOtherBrowser && mine.FailedAttempts < Limits.MaxFailedAttempts)))
                {
                    return (Started(mine.Id, normalized, ActivationStage.Code, resendAfter, current.Nonce), false, null);
                }
            }

            // Another browser gets a request of its own, never a ticket to the one that asked (review R1-N01); the code
            // from the e-mail opens it, so the owner is never stuck in it (review R1-Q04). Its budget is per network too,
            // under a ceiling of the address.
            if (others.Count(o => o.Source == source) >= Limits.MaxOtherBrowsersPerHour || others.Count >= Limits.MaxOtherBrowsersPerAddressPerHour)
            {
                // The oldest of them leaves the hour first.
                return (TooManyCodes(HourLeft(others[^1].CreatedAt, now)), false, null);
            }

            var other = new ActivationChallenge(hash, null, _codeProtector.Protect(Encoding.UTF8.GetBytes(NewCode(false))), now, now + Limits.CodeLifetime, forOtherBrowser: true, source: source);
            db.ActivationChallenges.Add(other);
            await db.SaveChangesAsync(cancellationToken);
            return (Started(other.Id, normalized, ActivationStage.Code, resendAfter), false, null);
        }

        if (used)
        {
            return (TooManyCodes(hourLeft), false, null);
        }

        // An account whose codes were guessed too often gets none during its pause; the answer stays the same (no
        // enumeration). After the ceiling it gets long codes.
        var user = await userManager.FindByEmailAsync(normalized);
        var eligible = user is { IsActive: true, AwaitsActivation: true } && !user.IsActivationPaused(now);
        if (user is not null && !eligible && user.AwaitsActivation && user.IsActivationPaused(now))
        {
            LogPaused(logger);
        }

        var code = NewCode(eligible && user!.LongActivationCodes);
        var challenge = new ActivationChallenge(hash, eligible ? user!.Id : null, _codeProtector.Protect(Encoding.UTF8.GetBytes(code)), now, now + Limits.CodeLifetime, source: source);
        db.ActivationChallenges.Add(challenge);
        if (eligible)
        {
            // The code goes out with the request that stores it, in the same transaction: neither without the other.
            outbox.Enqueue(AccountEmails.ActivationCode(user!, FormatCode(code), Limits.CodeLifetime, emailOptions.Value.SiteUrl));
        }

        await db.SaveChangesAsync(cancellationToken);
        return (Started(challenge.Id, normalized, ActivationStage.Code, ResendAfter(now, now)), true, eligible ? user : null);
    }

    /// <summary>
    /// Builds the answer to a code request.
    /// </summary>
    /// <param name="challengeId">The request.</param>
    /// <param name="email">The address.</param>
    /// <param name="stage">The stage.</param>
    /// <param name="resendAfter">Seconds until another code can be requested.</param>
    /// <param name="nonce">The browser's nonce, kept when the browser asks again; a new one otherwise.</param>
    /// <returns>The answer.</returns>
    private ActivationStart Started(Guid challengeId, string email, ActivationStage stage, int resendAfter, string? nonce = null)
        => new(
            _ticketProtector.Protect(string.Create(CultureInfo.InvariantCulture, $"{challengeId:N}|{nonce ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}|{email}"), TicketLifetime),
            new ActivationStatus(stage, email, resendAfter));

    /// <summary>
    /// Audits a code check of an account that opened nothing: the attempt and, when it started one, the pause or the end
    /// of the short codes.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="check">The reservation of the check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AuditFailureAsync(User user, CodeCheck check, CancellationToken cancellationToken)
    {
        // Review R1-W04-3: every check that compared nothing was written as one "during the pause", also for a blocked or
        // activated account, a code used or replaced and an address that changed; the entry names the reason now (the
        // answer to the person stays the same whatever it is).
        var details = check.Compares
            ? $"Спроба {check.FailedAttempts} (усього {user.ActivationFailures})"
            : $"Спроба {check.FailedAttempts} (код не перевіряється: {check.Skipped})";
        await audit.WriteAsync(AuditActions.ActivationFailed, user.Id, user.FullName, details, cancellationToken);
        switch (check.Outcome)
        {
            case ActivationFailureOutcome.Paused:
                await audit.WriteAsync(AuditActions.ActivationLocked, user.Id, user.FullName, $"{user.ActivationFailures}, до {user.ActivationPausedUntil:O}", cancellationToken);
                break;
            case ActivationFailureOutcome.LongCodes:
                await audit.WriteAsync(AuditActions.ActivationLocked, user.Id, user.FullName, $"{user.ActivationFailures}, надалі лише довгі коди (до нового запрошення або скидання пароля)", cancellationToken);
                break;
        }
    }

    /// <summary>
    /// Computes the seconds until another code can be requested.
    /// </summary>
    /// <param name="requestedAt">The moment of the last request.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The seconds (0 — now).</returns>
    private int ResendAfter(DateTimeOffset requestedAt, DateTimeOffset now)
        => Math.Max(0, (int)Math.Ceiling((requestedAt + Limits.ResendInterval - now).TotalSeconds));

    /// <summary>
    /// Determines whether a newer code was requested for the same address (only the newest is valid).
    /// </summary>
    /// <param name="challenge">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when replaced.</returns>
    private Task<bool> IsReplacedAsync(ActivationChallenge challenge, CancellationToken cancellationToken)
        => db.ActivationChallenges.AnyAsync(c => c.EmailHash == challenge.EmailHash && c.CreatedAt > challenge.CreatedAt && !c.ForOtherBrowser, cancellationToken);

    /// <summary>
    /// Finds the newest code request of an address (a request of another browser has no code of its own).
    /// </summary>
    /// <param name="emailHash">The stored form of the address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The request, or <see langword="null"/> when no code was requested.</returns>
    private Task<ActivationChallenge?> NewestCodeAsync(string emailHash, CancellationToken cancellationToken)
        => db.ActivationChallenges
            .Where(c => c.EmailHash == emailHash && !c.ForOtherBrowser)
            .OrderByDescending(static c => c.CreatedAt)
            .ThenByDescending(static c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Compares a typed code with the stored one in constant time. Once the account gets long codes, a six-digit code
    /// sent before opens nothing (it could be guessed).
    /// </summary>
    /// <param name="protectedCode">The stored code, encrypted.</param>
    /// <param name="typed">The code typed by the user.</param>
    /// <param name="longOnly">Whether only a long code is accepted.</param>
    /// <returns><see langword="true"/> when equal.</returns>
    private bool Matches(byte[] protectedCode, string? typed, bool longOnly)
    {
        byte[] expected;
        try
        {
            expected = _codeProtector.Unprotect(protectedCode);
        }
        catch (CryptographicException)
        {
            return false;
        }

        var longCode = expected.Length == LongCodeLength;
        if (longOnly && !longCode)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(ReadCode(typed, longCode)));
    }

    /// <summary>
    /// A code check reserved by <see cref="ReserveAsync"/>, or the answer that needs no comparison.
    /// </summary>
    /// <param name="Answer">The final answer (no code is compared), or <see langword="null"/> for a reservation.</param>
    /// <param name="EmailHash">The stored form of the address.</param>
    /// <param name="ChallengeId">The browser's request.</param>
    /// <param name="SentId">The request whose code is checked (the same, or the newest code of the address).</param>
    /// <param name="ProtectedCode">That code, encrypted.</param>
    /// <param name="User">The account the code belongs to, if any.</param>
    /// <param name="Compares">Whether the code is compared (an account that may activate, not paused, and a code that can
    /// still match); otherwise the check is counted on the request only.</param>
    /// <param name="LongOnly">Whether the account took only long codes before this check.</param>
    /// <param name="Outcome">What the reservation started on the account.</param>
    /// <param name="FailedAttempts">The checks counted on the request, this one included.</param>
    /// <param name="Skipped">Why the code is not compared (for the audit trail only), or <see langword="null"/> when it
    /// is.</param>
    private sealed record CodeCheck(
        Result<ActivatedAccount>? Answer,
        string? EmailHash,
        Guid ChallengeId,
        Guid SentId,
        byte[] ProtectedCode,
        User? User,
        bool Compares,
        bool LongOnly,
        ActivationFailureOutcome Outcome,
        int FailedAttempts,
        string? Skipped = null)
    {
        /// <summary>
        /// The answer of a check that compares no code.
        /// </summary>
        /// <param name="answer">The answer.</param>
        /// <returns>The check.</returns>
        public static CodeCheck Final(Result<ActivatedAccount> answer)
            => new(answer, null, Guid.Empty, Guid.Empty, [], null, false, false, ActivationFailureOutcome.Counted, 0);
    }
}
