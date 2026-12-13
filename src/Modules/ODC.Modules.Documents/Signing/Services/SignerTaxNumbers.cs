using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Domain;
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
/// cannot see, review R2-Q01), but only the account whose owner proved the key signs under it.
/// </summary>
/// <param name="master">The master database (the accounts).</param>
/// <param name="currentUser">The current user (whether they may enter their own number: the message names where).</param>
/// <param name="audit">The audit trail (the confirmation is audited in the master's trail).</param>
/// <param name="outbox">The e-mail outbox (the notice to the other holders of a number confirmed).</param>
/// <param name="emailOptions">The e-mail settings (the cabinet's address in the notice).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignerTaxNumbers(
    MasterDbContext master,
    ICurrentUser currentUser,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider)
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
    /// Reads the taxpayer number of the account, whether this account confirmed it and the account's e-mail (the
    /// statement of a confirmation names the account by it).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, whether it is confirmed and the e-mail, or <see cref="RequiredCode"/> without a number.</returns>
    public async Task<Result<(string TaxNumber, bool Confirmed, string Email)>> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var account = await master.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(static u => new { u.TaxNumber, u.TaxNumberConfirmedAt, u.Email })
            .FirstOrDefaultAsync(cancellationToken);
        return account?.TaxNumber is { Length: > 0 } taxNumber ? (taxNumber, account.TaxNumberConfirmedAt is not null, account.Email ?? string.Empty) : Required();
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
    /// only now, so nobody learns whether a number is taken without holding its key. One atomic statement, so two
    /// accounts confirming at the same moment cannot both (the unique index <see cref="User.ConfirmedTaxNumberIndex"/>),
    /// written in one transaction with its audit entry (<see cref="AuditActions.TaxNumberConfirmed"/>, the master's
    /// trail: the certificate's issuer and serial number, never the number), the evidence (<see cref="TaxNumberConfirmation"/>:
    /// the signed statement and the signature, review R2-W02) and a notice to every other account that holds the number
    /// unconfirmed (<see cref="AccountEmails.TaxNumberConfirmedElsewhere"/>, queued with <see cref="IEmailOutbox.Enqueue"/>
    /// so the same save writes it: it names neither this account nor the number) — an administrator who typed the number
    /// into the wrong account, or the number's owner whose other account can no longer sign, learns it at once.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="taxNumber">The number the verified certificate carries (the account's).</param>
    /// <param name="certificate">The verified certificate (named in the audit entry and the evidence).</param>
    /// <param name="statement">The statement the owner signed (the challenge's data).</param>
    /// <param name="signature">The verified signature file (an enveloped CAdES of the statement).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// Whether this call confirmed it (<see langword="false"/>: it was confirmed already, or the account holds another
    /// number now); or <see cref="TakenCode"/>.
    /// </returns>
    public async Task<Result<bool>> ConfirmAsync(Guid userId, string taxNumber, SignerCertificate certificate, byte[] statement, byte[] signature, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (await IsConfirmedElsewhereAsync(userId, taxNumber, cancellationToken))
        {
            return Taken();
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
                    var changed = await master.Users
                        .Where(u => u.Id == userId && u.TaxNumber == taxNumber && u.TaxNumberConfirmedAt == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(static u => u.TaxNumberConfirmedAt, now), ct);
                    if (changed == 0)
                    {
                        return false;
                    }

                    master.Add(new TaxNumberConfirmation(userId, statement, signature, certificate.IssuerName, certificate.SerialNumber, now));
                    var told = await TellOtherHoldersAsync(userId, taxNumber, ct);
                    var details = told > 0
                        ? $"{certificate.IssuerName}, № {certificate.SerialNumber}; повідомлено інші облікові записи з цим номером: {told}"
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
            return Taken();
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
    /// Whether another account confirmed the number.
    /// </summary>
    /// <param name="userId">The account asking.</param>
    /// <param name="taxNumber">The number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it did.</returns>
    private Task<bool> IsConfirmedElsewhereAsync(Guid userId, string taxNumber, CancellationToken cancellationToken)
        => master.Users.AsNoTracking().AnyAsync(u => u.TaxNumber == taxNumber && u.Id != userId && u.TaxNumberConfirmedAt != null, cancellationToken);

    /// <summary>
    /// Queues the notice to every other account that holds the number unconfirmed (review R2-W02): it can no longer
    /// sign under it. Written by the save of the confirmation.
    /// </summary>
    /// <param name="userId">The account that confirmed the number.</param>
    /// <param name="taxNumber">The number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many accounts hold it (each told when e-mail is configured).</returns>
    private async Task<int> TellOtherHoldersAsync(Guid userId, string taxNumber, CancellationToken cancellationToken)
    {
        var holders = await master.Users.AsNoTracking()
            .Where(u => u.TaxNumber == taxNumber && u.Id != userId && u.TaxNumberConfirmedAt == null && u.Email != null)
            .OrderBy(static u => u.Id)
            .ToListAsync(cancellationToken);
        if (outbox.IsEnabled)
        {
            foreach (var holder in holders)
            {
                outbox.Enqueue(AccountEmails.TaxNumberConfirmedElsewhere(holder, emailOptions.Value.SiteUrl));
            }
        }

        return holders.Count;
    }

    /// <summary>
    /// Takes back what a confirmation that did not save added to the master's unit of work: its evidence and its notices.
    /// </summary>
    private void Forget()
    {
        outbox.Discard();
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
