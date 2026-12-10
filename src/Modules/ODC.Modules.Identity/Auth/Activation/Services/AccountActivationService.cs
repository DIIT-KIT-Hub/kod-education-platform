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
using ODC.Platform.Infrastructure.Persistence.Contexts;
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
/// and an hourly limit per address (requests of one address are serialized), bound to the browser by an encrypted
/// <c>HttpOnly</c> cookie with a nonce of its own: the browser that enters the right code is the only one that may choose
/// the password.
/// </para>
/// <para>
/// After <see cref="ActivationOptions.MaxFailedAttemptsInTotal"/> wrong codes the account is sent only long codes
/// (<see cref="LongCodeLength"/> characters of <see cref="LongCodeAlphabet"/>: 60 bits) and pauses no more (review
/// R1-N01): anyone who knows the address can type wrong codes, so a ceiling that blocked the account until an
/// administrator let a stranger lock the owner out in a few hours; a long code cannot be guessed, so brute force stays
/// impossible (review R1-T02) while the owner can always activate with the code from the mailbox.
/// </para>
/// <para>
/// Another browser asking for a code while the last one still stands (the pause between codes, or while it is open and
/// the address used up its codes of the hour) never gets a ticket to it (review R1-N01): it gets a request of its own
/// (<see cref="ActivationChallenge.ForOtherBrowser"/>, at most <see cref="ActivationOptions.MaxOtherBrowsersPerHour"/> an
/// hour) with attempts of its own, so it never uses up the attempts of the browser that asked. A code typed there is
/// checked against the newest code of the address — the owner may have asked from another browser, or a stranger may have
/// asked first, and the owner has the code either way: the owner's browser is never given a request the e-mailed code
/// does not open (review R1-Q04). Every wrong code counts toward the account, so the guesses stay bounded. The same
/// browser asking again keeps its request.
/// </para>
/// <para>
/// No account enumeration: every valid address gets the same answer, the same limits and the same minimum duration; a
/// request for an address without an account waiting for activation is stored too, but no e-mail is sent and no code
/// can match it. A paused account behaves exactly like that (review R1-T04): no e-mail, codes that never match,
/// the same answers to wrong codes — also at the moment its pause begins.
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
    /// Requests a code for an address. Every valid address gets the same answer; only an active account waiting for
    /// activation receives an e-mail.
    /// </summary>
    /// <param name="email">The address typed by the user.</param>
    /// <param name="current">The activation this browser already holds (its cookie), if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cookie value and the state, or an error (invalid address, too many requests, no e-mail).</returns>
    public async Task<Result<ActivationStart>> StartAsync(string? email, ActivationFlow? current, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        var result = await IssueAsync(email, current, cancellationToken);
        var remaining = Limits.MinimumRequestDuration - timeProvider.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, timeProvider, cancellationToken);
        }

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
    /// Gets the state of an activation (after a reload of the page).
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
        if (challenge.IsUsable(now, Limits.MaxFailedAttempts))
        {
            if (challenge.VerifiedAt is not null)
            {
                // Entered in this browser: the password step stays open (a newer code changes nothing); in another
                // browser: this one has nothing left to do.
                stage = challenge.IsVerifiedBy(BrowserOf(flow)) ? ActivationStage.Password : ActivationStage.Expired;
            }
            else if (challenge.ForOtherBrowser || !await IsReplacedAsync(challenge, cancellationToken))
            {
                // A request of another browser follows the newest code, so a newer one does not end it.
                stage = ActivationStage.Code;
            }
        }

        return new ActivationStatus(stage, flow.Email, ResendAfter(challenge.CreatedAt, now));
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
        var remaining = Limits.MinimumRequestDuration - timeProvider.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, timeProvider, cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Sets the first password of the account whose code was entered and ends the activation.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="password">The new password (checked by the password policy).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The activated user, or an error.</returns>
    public async Task<Result<User>> CompleteAsync(ActivationFlow flow, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var now = timeProvider.GetUtcNow();
        var challenge = await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == flow.ChallengeId, cancellationToken);
        if (challenge is not { VerifiedAt: not null, UserId: { } userId } || !challenge.IsVerifiedBy(BrowserOf(flow)) || !challenge.IsUsable(now, Limits.MaxFailedAttempts))
        {
            return Expired();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not { IsActive: true, AwaitsActivation: true })
        {
            return Expired();
        }

        // The owner proved the address; the password goes through every validator (length, breached passwords).
        user.EmailConfirmed = true;
        user.ResetActivationFailures();
        var result = await userManager.AddPasswordAsync(user, password ?? string.Empty);
        if (!result.Succeeded)
        {
            user.EmailConfirmed = false;
            return Error.Validation(string.Join(" ", result.Errors.Select(static e => e.Description)), "identity");
        }

        db.ActivationChallenges.RemoveRange(await db.ActivationChallenges.Where(c => c.EmailHash == challenge.EmailHash).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(AuditActions.AccountActivated, user.Id, user.FullName, null, cancellationToken);
        return user;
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
    private static ActivatedAccount Activated(User user) => new(user.FirstName, user.TwoFactorEnabled, user.PhotoId is not null);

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
    /// <returns>The error.</returns>
    private static Error TooManyCodes()
        => new("too_many_codes", Texts.T("Забагато запитів коду для цієї адреси. Спробуйте пізніше."), ErrorType.TooManyRequests);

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
    /// Checks a code. A wrong code counts toward the limits of its request and its account; the right one opens the
    /// password step for this browser only. A request of another browser is checked against the newest code of the
    /// address, which the right code then ends for every other browser.
    /// </summary>
    /// <param name="flow">The activation.</param>
    /// <param name="code">The code typed by the user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or an error.</returns>
    private async Task<Result<ActivatedAccount>> CheckCodeAsync(ActivationFlow flow, string? code, CancellationToken cancellationToken)
    {
        // Parallel guesses of one code collide on the row version: each is counted after a reload, none slips through.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var now = timeProvider.GetUtcNow();
            var challenge = await db.ActivationChallenges.FirstOrDefaultAsync(c => c.Id == flow.ChallengeId, cancellationToken);
            if (challenge is null || !challenge.IsUsable(now, Limits.MaxFailedAttempts))
            {
                return Expired();
            }

            if (challenge.VerifiedAt is not null)
            {
                // Entered before by this browser (the page was reloaded): the password step is still open; by another
                // one: never.
                var verified = challenge.UserId is { } verifiedId ? await userManager.FindByIdAsync(verifiedId.ToString()) : null;
                return challenge.IsVerifiedBy(BrowserOf(flow)) && verified is { IsActive: true, AwaitsActivation: true } ? Activated(verified) : Expired();
            }

            // The code this request is checked against: its own, while no newer one replaced it; for a request of another
            // browser, the newest code of the address while it can still be entered.
            var sent = challenge.ForOtherBrowser
                ? await NewestCodeAsync(challenge.EmailHash, cancellationToken)
                : challenge;
            if (sent is null || (challenge.ForOtherBrowser ? !sent.HasOpenCode(now) : await IsReplacedAsync(challenge, cancellationToken)))
            {
                return Expired();
            }

            // A paused account answers like an address without one: its codes never match and the guesses are counted by
            // the request only (review R1-T04).
            var user = sent.UserId is { } userId ? await userManager.FindByIdAsync(userId.ToString()) : null;
            var silent = user is null || user.IsActivationPaused(now);
            if (!silent && user is not null && Matches(sent, code, user.LongActivationCodes))
            {
                if (!user.IsActive || !user.AwaitsActivation)
                {
                    return Expired();
                }

                challenge.MarkVerified(now, now + Limits.PasswordStepLifetime, BrowserOf(flow), user.Id);
                if (sent != challenge)
                {
                    // Entered in another browser's request: the code opens nothing more, for the browser that asked for
                    // it either.
                    sent.EndCode(now);
                }

                if (!await TrySaveAsync(challenge, cancellationToken))
                {
                    continue;
                }

                return Activated(user);
            }

            challenge.RecordFailure();
            var outcome = ActivationFailureOutcome.Counted;
            if (!silent)
            {
                outcome = user!.RecordActivationFailure(now, Limits.MaxFailedAttemptsPerAccount, Limits.MaxFailedAttemptsInTotal, Limits.FirstAccountPause, Limits.LongestAccountPause);

                // A new concurrency stamp: wrong codes typed at once in the requests of several browsers collide on the
                // account's row and are each counted after a reload, none lost.
                user.ConcurrencyStamp = Guid.NewGuid().ToString();
            }

            if (!await TrySaveAsync(challenge, cancellationToken))
            {
                continue;
            }

            if (user is not null)
            {
                await AuditFailureAsync(user, challenge, silent, outcome, cancellationToken);
            }

            // The pause begins without a word: the answer is the one of any wrong code (review R1-T04).
            var left = Limits.MaxFailedAttempts - challenge.FailedAttempts;
            return left <= 0
                ? Expired()
                : Error.Validation(Texts.T("Код неправильний. Залишилось спроб: {0}.", left), InvalidCode);
        }

        return Expired();
    }

    /// <summary>
    /// Creates a code request (or reuses the last one during the pause) and sends the code to an eligible account.
    /// </summary>
    /// <param name="email">The address typed by the user.</param>
    /// <param name="current">The activation this browser already holds, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cookie value and the state, or an error.</returns>
    private async Task<Result<ActivationStart>> IssueAsync(string? email, ActivationFlow? current, CancellationToken cancellationToken)
    {
        var normalized = EmailAddress.Normalize(email);
        if (normalized is null)
        {
            return Error.Validation(Texts.T("Вкажіть коректну адресу електронної пошти."));
        }

        if (!outbox.IsEnabled)
        {
            return new Error("email_unavailable", Texts.T("Надсилання листів не налаштовано, тому активація зараз недоступна. Зверніться до адміністратора."), ErrorType.Unavailable);
        }

        var hash = HashEmail(userManager.NormalizeEmail(normalized));
        var issued = await ModelRules.InTransactionAsync(db, ct => IssueInTransactionAsync(hash, normalized, current, ct), cancellationToken);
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
    /// lock on PostgreSQL), so parallel requests cannot pass the pause or the hourly limit together. The e-mail with the
    /// code is written into the outbox by the same save.
    /// </summary>
    /// <param name="hash">The stored form of the address.</param>
    /// <param name="normalized">The normalized address.</param>
    /// <param name="current">The activation this browser already holds, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, whether a request was stored and the account the code goes to.</returns>
    private async Task<(Result<ActivationStart> Result, bool Created, User? Recipient)> IssueInTransactionAsync(string hash, string normalized, ActivationFlow? current, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({hash}, 0))", cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        var hourAgo = now.AddHours(-1);
        var recent = await db.ActivationChallenges
            .Where(c => c.EmailHash == hash && c.CreatedAt > hourAgo)
            .OrderByDescending(static c => c.CreatedAt)
            .Select(static c => new { c.Id, c.CreatedAt, c.ExpiresAt, c.VerifiedAt, c.ForOtherBrowser, c.FailedAttempts })
            .ToListAsync(cancellationToken);
        var codes = recent.Where(static c => !c.ForOtherBrowser).ToList();

        // During the pause the last code stays: it still works and no new e-mail goes out. So does an open code once the
        // address used up its codes of the hour: a browser that did not ask for it still gets a request that code opens.
        var latest = codes.Count > 0 ? codes[0] : null;
        var open = latest is { VerifiedAt: null } && latest.ExpiresAt > now;
        var used = codes.Count >= Limits.MaxCodesPerHour;
        if (open && (latest!.CreatedAt + Limits.ResendInterval > now || used))
        {
            var resendAfter = used
                ? Math.Max(ResendAfter(latest.CreatedAt, now), (int)Math.Ceiling((codes[Limits.MaxCodesPerHour - 1].CreatedAt.AddHours(1) - now).TotalSeconds))
                : ResendAfter(latest.CreatedAt, now);

            // The same browser keeps its request (and its nonce): the one of the code, or its own one, while usable.
            if (current is not null
                && recent.FirstOrDefault(c => c.Id == current.ChallengeId) is { VerifiedAt: null } mine
                && (mine.Id == latest.Id || (mine.ForOtherBrowser && mine.ExpiresAt > now && mine.FailedAttempts < Limits.MaxFailedAttempts)))
            {
                return (Started(mine.Id, normalized, ActivationStage.Code, resendAfter, current.Nonce), false, null);
            }

            // Another browser gets a request of its own, never a ticket to the one that asked (review R1-N01); the code
            // from the e-mail opens it, so the owner is never stuck in it (review R1-Q04).
            if (recent.Count - codes.Count >= Limits.MaxOtherBrowsersPerHour)
            {
                return (TooManyCodes(), false, null);
            }

            var other = new ActivationChallenge(hash, null, _codeProtector.Protect(Encoding.UTF8.GetBytes(NewCode(false))), now, now + Limits.CodeLifetime, forOtherBrowser: true);
            db.ActivationChallenges.Add(other);
            await db.SaveChangesAsync(cancellationToken);
            return (Started(other.Id, normalized, ActivationStage.Code, resendAfter), false, null);
        }

        if (used)
        {
            return (TooManyCodes(), false, null);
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
        var challenge = new ActivationChallenge(hash, eligible ? user!.Id : null, _codeProtector.Protect(Encoding.UTF8.GetBytes(code)), now, now + Limits.CodeLifetime);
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
    /// Audits a wrong code of an account: the attempt and, when it started one, the pause or the end of the codes.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="challenge">The request.</param>
    /// <param name="silent">Whether the account was paused already (the code was not compared).</param>
    /// <param name="outcome">What the wrong code started.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AuditFailureAsync(User user, ActivationChallenge challenge, bool silent, ActivationFailureOutcome outcome, CancellationToken cancellationToken)
    {
        var details = silent
            ? $"Спроба {challenge.FailedAttempts} під час паузи (код не перевіряється)"
            : $"Спроба {challenge.FailedAttempts} (усього {user.ActivationFailures})";
        await audit.WriteAsync(AuditActions.ActivationFailed, user.Id, user.FullName, details, cancellationToken);
        switch (outcome)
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
    /// <param name="challenge">The request that holds the code.</param>
    /// <param name="typed">The code typed by the user.</param>
    /// <param name="longOnly">Whether only a long code is accepted.</param>
    /// <returns><see langword="true"/> when equal.</returns>
    private bool Matches(ActivationChallenge challenge, string? typed, bool longOnly)
    {
        byte[] expected;
        try
        {
            expected = _codeProtector.Unprotect(challenge.ProtectedCode);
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
    /// Saves the changes of a code check; a parallel change of the same rows makes the caller start over.
    /// </summary>
    /// <param name="challenge">The changed request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when saved.</returns>
    private async Task<bool> TrySaveAsync(ActivationChallenge challenge, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // The requests and the account are read again on the next attempt: the account too, or the count the failed
            // save added to it would be added again (review M29), and the code request a request of another browser
            // ended, or it would stay ended in memory.
            db.Entry(challenge).State = EntityState.Detached;
            var stale = exception.Entries
                .Concat(db.ChangeTracker.Entries<ActivationChallenge>())
                .Concat(db.ChangeTracker.Entries<User>().Where(static e => e.State == EntityState.Modified))
                .ToList();
            foreach (var entry in stale)
            {
                entry.State = EntityState.Detached;
            }

            return false;
        }
    }
}
