using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The taxpayer number (РНОКПП) a person signs under. A signature is the signer's only when the certificate carries the
/// number an administrator entered in the account (<see cref="DocumentSignatureVerifier"/>); without one nobody signs
/// (a name alone would let a namesake's key pass, review C1), and the person learns it before reading their key. The
/// number is bound to the account (<see cref="User.TaxNumberConfirmedAt"/>) only by a signature of the cabinet's own
/// challenge (<see cref="TaxNumberChallenges"/>: the account, the number and a one-time code, signed in the browser with
/// the key, review R2-V01) — never by a document signature or a file of the signing tool, whose bytes the owner may have
/// signed anywhere: an administrator who typed another person's number into a stooge account and sent a signature of
/// theirs obtained elsewhere would bind the number to the stooge and lock the owner out. A document signature and a file
/// of the signing tool require the number confirmed by this account (<see cref="RequireConfirmedAsync"/>). An
/// administrator may type a number another organization's account already holds (they are told nothing of accounts they
/// cannot see, review R2-Q01), but only the account whose owner proved the key signs under it. A challenge is issued
/// only for an address its owner proved (review R2-Y01: <see cref="EmailUnconfirmedCode"/>), so the statement never
/// names an address an administrator typed into a stooge account.
/// </summary>
/// <param name="master">The master database (the accounts).</param>
/// <param name="currentUser">The current user (whether they may enter their own number: the message names where).</param>
/// <param name="audit">The audit trail (the confirmation is audited in the master's trail).</param>
/// <param name="outbox">The e-mail outbox (the notice to the other holders of a number confirmed).</param>
/// <param name="emailOptions">The e-mail settings (the cabinet's address in the notice).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="saves">Asks whether the sign-in of the request stands (a confirmation changes the account).</param>
internal sealed class SignerTaxNumbers(
    MasterDbContext master,
    ICurrentUser currentUser,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider,
    AccountSaves saves)
{
    /// <summary>
    /// The error code of "the account has no taxpayer number" (the signing window shows the message in its step).
    /// </summary>
    public const string RequiredCode = "tax_number_required";

    /// <summary>
    /// The error code of "another account signs under this number": its owner confirmed it first (told only after a
    /// verified signature of the challenge: <see cref="ConfirmAsync"/>).
    /// </summary>
    public const string TakenCode = "tax_number_taken";

    /// <summary>
    /// The error code of "the number of the account is not confirmed yet": the client confirms it (a signature of the
    /// challenge) before it signs, so this is a safety net.
    /// </summary>
    public const string UnconfirmedCode = "tax_number_unconfirmed";

    /// <summary>
    /// The error code of "the account's e-mail is not proven" (review R2-Y01): the statement names the account by its
    /// address, so its owner proves the address first (the profile's confirmation or the activation).
    /// </summary>
    public const string EmailUnconfirmedCode = "email_unconfirmed";

    /// <summary>
    /// The most notices one confirmation queues to the other holders of the number (review R2-Y03): the rest are counted
    /// in the audit entry, and a platform administrator finds them by the number (the users list's filter, the card).
    /// </summary>
    public const int MaxNotices = 10;

    /// <summary>
    /// Whether the current user may enter their own taxpayer number in the profile: whoever may change their account as
    /// a whole there (a platform administrator, <c>administration.all</c>); everyone else asks an administrator, who
    /// enters it in the employee's card.
    /// </summary>
    /// <param name="currentUser">The current user.</param>
    /// <returns>Whether they may.</returns>
    public static bool CanEnterOwn(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.Has(Permissions.Administration.AllOrganizations);
    }

    /// <summary>
    /// The refusal of a challenge for an account whose owner has not proven its e-mail (review R2-Y01): the statement
    /// names the account by that address.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error EmailUnconfirmed() => new(
        EmailUnconfirmedCode,
        Texts.T("Спершу підтвердьте свою адресу електронної пошти в профілі: заява про РНОКПП називає Ваш обліковий запис за цією адресою, тож вона має бути підтверджена Вами."),
        ErrorType.Conflict);

    /// <summary>
    /// Reads the taxpayer number of the account, refusing the signature when there is none (the signing turn: the
    /// client confirms the number after the key is read, before it signs).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see cref="RequiredCode"/>.</returns>
    public async Task<Result<string>> RequireAsync(Guid userId, CancellationToken cancellationToken)
    {
        var taxNumber = await master.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(static u => u.TaxNumber)
            .FirstOrDefaultAsync(cancellationToken);
        return taxNumber is { Length: > 0 } ? taxNumber : Required();
    }

    /// <summary>
    /// Reads the taxpayer number of the account, whether this account confirmed it, the account's e-mail (the statement
    /// of a confirmation names the account by it) and whether its owner proved that address.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The number, whether it is confirmed, the e-mail and whether it is proven, or <see cref="RequiredCode"/> without a
    /// number.
    /// </returns>
    public async Task<Result<(string TaxNumber, bool Confirmed, string Email, bool EmailConfirmed)>> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var account = await master.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(static u => new { u.TaxNumber, u.TaxNumberConfirmedAt, u.Email, u.EmailConfirmed })
            .FirstOrDefaultAsync(cancellationToken);
        return account?.TaxNumber is { Length: > 0 } taxNumber
            ? (taxNumber, account.TaxNumberConfirmedAt is not null, account.Email ?? string.Empty, account.EmailConfirmed)
            : Required();
    }

    /// <summary>
    /// Reads the taxpayer number of the account for a signature it submits (a document's or a file of the signing tool):
    /// the number must be there and confirmed by this account (<see cref="ConfirmAsync"/>). Checked before the signature
    /// is read or verified. Whether another account confirmed the number is not told here — only to the owner of the
    /// key, after a verified signature of the challenge (<see cref="ConfirmAsync"/>) — so an administrator who typed a
    /// number into an account learns nothing of the other accounts by submitting signatures from it (review R2-Q01).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number; <see cref="RequiredCode"/> without one; else <see cref="UnconfirmedCode"/> while this account has not confirmed it.</returns>
    public async Task<Result<string>> RequireConfirmedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var account = await ReadAsync(userId, cancellationToken);
        if (!account.IsSuccess)
        {
            return account.Error;
        }

        return account.Value.Confirmed ? account.Value.TaxNumber : Unconfirmed();
    }

    /// <summary>
    /// Confirms the number for the account once a signature of the cabinet's challenge with a certificate carrying it
    /// was verified: the key's holder proved it is theirs. Refused when another account's owner confirmed it first —
    /// only now, so nobody learns whether a number is taken without holding its key — and audited then in the platform's
    /// trail (<see cref="AuditActions.TaxNumberTaken"/>, review R2-Q01: both accounts and the certificate, never the
    /// number), so a platform administrator learns of a stooge account. A statement confirms once (review R2-W03: the
    /// unique digest of <see cref="TaxNumberConfirmation.StatementHash"/>; a replay is refused as an invalid challenge).
    /// One atomic statement, so two accounts confirming at the same moment cannot both (the unique index
    /// <see cref="User.ConfirmedTaxNumberIndex"/>); it gives the account a new concurrency stamp (review R2-W03), so a
    /// save of the account loaded before it fails and is made again on the confirmed account instead of writing the
    /// confirmation away. Written in one transaction with its audit entry (<see cref="AuditActions.TaxNumberConfirmed"/>,
    /// the master's trail: the certificate's issuer and serial number, never the number, how many other accounts hold
    /// the number and which were told), the evidence (<see cref="TaxNumberConfirmation"/>: the signed statement and the
    /// signature, review R2-W02) and a notice to at most <see cref="MaxNotices"/> other accounts that hold the number
    /// unconfirmed at an address their owner proved (<see cref="AccountEmails.TaxNumberConfirmedElsewhere"/>, queued with
    /// <see cref="IEmailOutbox.Enqueue"/> so the same save writes it: it names neither this account nor the number;
    /// reviews R2-Y02, R2-Y03) — an administrator who typed the number into the wrong account, or the number's owner
    /// whose other account can no longer sign, learns it at once.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="taxNumber">The number the verified certificate carries (the account's).</param>
    /// <param name="certificate">The verified certificate (named in the audit entry and the evidence).</param>
    /// <param name="statement">The statement the owner signed (the challenge's data).</param>
    /// <param name="signature">The verified signature file (an enveloped CAdES of the statement).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// Whether this call confirmed it (<see langword="false"/>: it was confirmed already, or the account holds another
    /// number now); or <see cref="TakenCode"/>; or <see cref="TaxNumberChallenges.InvalidCode"/> for a statement that
    /// confirmed a number before.
    /// </returns>
    public async Task<Result<bool>> ConfirmAsync(Guid userId, string taxNumber, SignerCertificate certificate, byte[] statement, byte[] signature, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var digest = TaxNumberConfirmation.HashOf(statement);
        if (await master.Set<TaxNumberConfirmation>().AsNoTracking().AnyAsync(c => c.StatementHash == digest, cancellationToken))
        {
            return TaxNumberChallenges.Invalid();
        }

        if (await FindConfirmedElsewhereAsync(userId, taxNumber, cancellationToken) is { } holder)
        {
            return await RefuseTakenAsync(userId, holder, certificate, cancellationToken);
        }

        try
        {
            var now = timeProvider.GetUtcNow();
            return await ModelRules.InTransactionAsync(
                master,
                async ct =>
                {
                    // An attempt the execution strategy repeats starts from nothing the failed one left in the unit of work.
                    Forget();

                    // Only while the sign-in of the request stands (review R1-A02).
                    await saves.EnsureSignInStandsAsync(userId, SignInLock.FamilyAndAccount, ct);
                    var stamp = Guid.NewGuid().ToString();
                    var changed = await master.Users
                        .Where(u => u.Id == userId && u.TaxNumber == taxNumber && u.TaxNumberConfirmedAt == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(static u => u.TaxNumberConfirmedAt, now).SetProperty(static u => u.ConcurrencyStamp, stamp), ct);
                    if (changed == 0)
                    {
                        return false;
                    }

                    master.Add(new TaxNumberConfirmation(userId, statement, signature, certificate.IssuerName, certificate.SerialNumber, now));
                    var (holders, told) = await TellOtherHoldersAsync(userId, taxNumber, ct);
                    var details = holders > 0
                        ? $"{certificate.IssuerName}, № {certificate.SerialNumber}; інших облікових записів із цим номером: {holders}; повідомлено ({told.Count}): {string.Join(", ", told)}"
                        : $"{certificate.IssuerName}, № {certificate.SerialNumber}";
                    audit.Add(AuditActions.TaxNumberConfirmed, nameof(User), userId.ToString(), details, AuditTrail.Platform);
                    await master.SaveChangesAsync(ct);
                    return true;
                },
                cancellationToken);
        }
        catch (Exception exception) when (DatabaseErrors.ViolatesUniqueIndex(exception, User.ConfirmedTaxNumberIndex))
        {
            Forget();
            return await FindConfirmedElsewhereAsync(userId, taxNumber, cancellationToken) is { } winner
                ? await RefuseTakenAsync(userId, winner, certificate, cancellationToken)
                : Taken();
        }
        catch (Exception exception) when (DatabaseErrors.ViolatesUniqueIndex(exception, TaxNumberConfirmation.StatementHashIndex))
        {
            // The same statement confirmed in a parallel request: it confirms once.
            Forget();
            return TaxNumberChallenges.Invalid();
        }
        catch
        {
            Forget();
            throw;
        }
    }

    /// <summary>
    /// The refusal of a signature under a number another account's owner confirmed first.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Taken() => new(
        TakenCode,
        Texts.T("Ваш РНОКПП уже підтверджено підписом в іншому обліковому записі кабінету: одна людина підписує лише з одного облікового запису. Зверніться до адміністратора всіх організацій."),
        ErrorType.Conflict);

    /// <summary>
    /// The refusal of a signature under a number this account has not confirmed yet.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Unconfirmed() => new(
        UnconfirmedCode,
        Texts.T("Підтвердьте РНОКПП підписом перед першим підписанням: кабінет пов'язує номер з обліковим записом лише після підпису Вашим ключем запиту на підтвердження."),
        ErrorType.Conflict);

    /// <summary>
    /// The account that confirmed the number, if another one did.
    /// </summary>
    /// <param name="userId">The account asking.</param>
    /// <param name="taxNumber">The number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The other account, or <see langword="null"/>.</returns>
    private async Task<Guid?> FindConfirmedElsewhereAsync(Guid userId, string taxNumber, CancellationToken cancellationToken)
        => await master.Users.AsNoTracking()
            .Where(u => u.TaxNumber == taxNumber && u.Id != userId && u.TaxNumberConfirmedAt != null)
            .Select(static u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Refuses the number as taken and audits it in the platform's trail (review R2-Q01): the owner of the key just proved
    /// the number while another account holds it confirmed — a stooge account, or the owner's second one. The entry names
    /// both accounts and the certificate, never the number, and is saved at once (the refused request saves nothing else).
    /// </summary>
    /// <param name="userId">The account that proved the key.</param>
    /// <param name="holder">The account that confirmed the number before.</param>
    /// <param name="certificate">The verified certificate.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="TakenCode"/>.</returns>
    private async Task<Error> RefuseTakenAsync(Guid userId, Guid holder, SignerCertificate certificate, CancellationToken cancellationToken)
    {
        audit.Add(
            AuditActions.TaxNumberTaken,
            nameof(User),
            userId.ToString(),
            $"{certificate.IssuerName}, № {certificate.SerialNumber}; номер уже підтверджено в обліковому записі {holder}",
            AuditTrail.Platform);
        await master.SaveChangesAsync(cancellationToken);
        return Taken();
    }

    /// <summary>
    /// Queues the notice to the other accounts that hold the number unconfirmed (review R2-W02): they can no longer sign
    /// under it. Only an address its owner proved is told (review R2-Y02: an address nobody proved may be anyone's), at
    /// most <see cref="MaxNotices"/> of them (review R2-Y03: a mass import must not make the confirmation's save
    /// unbounded); written by the save of the confirmation.
    /// </summary>
    /// <param name="userId">The account that confirmed the number.</param>
    /// <param name="taxNumber">The number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many other accounts hold the number unconfirmed, and the accounts told (none when e-mail is off).</returns>
    private async Task<(int Holders, IReadOnlyList<Guid> Told)> TellOtherHoldersAsync(Guid userId, string taxNumber, CancellationToken cancellationToken)
    {
        var others = master.Users.AsNoTracking().Where(u => u.TaxNumber == taxNumber && u.Id != userId && u.TaxNumberConfirmedAt == null);
        var holders = await others.CountAsync(cancellationToken);
        if (holders == 0 || !outbox.IsEnabled)
        {
            return (holders, []);
        }

        var recipients = await others
            .Where(static u => u.Email != null && u.EmailConfirmed)
            .OrderBy(static u => u.Id)
            .Take(MaxNotices)
            .ToListAsync(cancellationToken);
        foreach (var recipient in recipients)
        {
            outbox.Enqueue(AccountEmails.TaxNumberConfirmedElsewhere(recipient, emailOptions.Value.SiteUrl));
        }

        return (holders, [.. recipients.Select(static u => u.Id)]);
    }

    /// <summary>
    /// Takes back what a confirmation that did not save added to the master's unit of work: its evidence, its notices and
    /// its audit entry (review R2-Z02: the entry of an attempt rolled back waited on, and the next attempt, or the refusal
    /// of a number taken, wrote it besides its own).
    /// </summary>
    private void Forget()
    {
        outbox.Discard();
        audit.Discard();
        foreach (var entry in master.ChangeTracker.Entries<TaxNumberConfirmation>().Where(static e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// The refusal of a signature of an account without a taxpayer number: a person who may enter their own number is
    /// sent to the profile, anyone else to an administrator.
    /// </summary>
    /// <returns>The error.</returns>
    private Error Required() => new(
        RequiredCode,
        CanEnterOwn(currentUser)
            ? Texts.T("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна: сервер приймає лише підпис ключем, у сертифікаті якого Ваш РНОКПП. Внесіть свій РНОКПП у профілі (розділ «Профіль»).")
            : Texts.T("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна: сервер приймає лише підпис ключем, у сертифікаті якого Ваш РНОКПП. Попросіть адміністратора кабінету внести його у Вашу картку працівника."),
        ErrorType.Forbidden);
}
