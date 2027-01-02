using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Dtos;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The invitations of people without an account on the author's side: whether one may invite, the invitation every sending
/// makes, its letter, and the end of those the document no longer waits for.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="organization">The organization, and why the user acts in it.</param>
/// <param name="emails">The queue of the e-mails.</param>
/// <param name="dataProtection">Encrypts a code until its letter is queued.</param>
/// <param name="options">The settings of the signing.</param>
/// <param name="limits">The author's limit.</param>
/// <param name="emailOptions">The address of the cabinet.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExternalInvitations(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    OrganizationContext organization,
    IEmailOutbox emails,
    IDataProtectionProvider dataProtection,
    IOptions<ExternalSigningOptions> options,
    IOptions<ExternalRateLimitOptions> limits,
    IOptions<EmailOptions> emailOptions,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The purpose of the encryption of a code that waits for its letter.
    /// </summary>
    internal const string Purpose = "ODC.Documents.ExternalInvitationCode.v1";

    /// <summary>
    /// The code of the refusal while the signing without an account is turned off.
    /// </summary>
    internal const string OffCode = "external_signing_off";

    /// <summary>
    /// The code of the refusal when the day's letters are used up.
    /// </summary>
    internal const string LimitCode = "external_invitation_limit";

    /// <summary>
    /// Encrypts the codes.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Tells where the invitations of the present sending stand.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invitations by the place on the route.</returns>
    public async Task<Dictionary<Guid, ExternalInvitationDto>> DescribeAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.InvitedSigners.Count == 0 || document.SubmittedAt is not { } sentAt)
        {
            return [];
        }

        var now = timeProvider.GetUtcNow();
        var today = DayOf(now);
        var isAuthor = document.AuthorId == currentUser.Id && organization.Access != OrganizationAccess.Guest;
        var invitations = await db.Set<ExternalInvitation>().AsNoTracking().Where(i => i.DocumentId == document.Id && i.SentAt == sentAt).ToListAsync(cancellationToken);
        return invitations.ToDictionary(static i => i.InvitedSignerId, i =>
        {
            var state = i.IsLive && i.ExpiresAt <= now ? ExternalInvitationState.Expired : i.State;
            var isAwaited = isAuthor && IsAwaited(document, i.InvitedSignerId);
            return new ExternalInvitationDto(i.Id, state, i.ExpiresAt, i.LetterAt, isAwaited && options.Value.Enabled && i.MaySend(today), isAwaited && i.IsLive);
        });
    }

    /// <summary>
    /// Whether a person with a certificate issued in the EU may stand on a route: the cabinet takes such signers, and the
    /// route's signatures are made for the EU (PAdES or ASiC-E), since that person signs in a program of their own.
    /// </summary>
    /// <param name="named">Whether the route names such a person.</param>
    /// <param name="international">Whether its signatures are made for the EU.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public Error? CheckEuropean(bool named, bool international)
    {
        if (!named)
        {
            return null;
        }

        if (options.Value is not { Enabled: true, European.Enabled: true })
        {
            return Error.Validation(Texts.T("Підписантів із сертифікатом, виданим у ЄС, кабінет зараз не приймає. Приберіть такого підписанта з маршруту або зверніться до адміністратора."), EuropeanIdentifier.OffCode);
        }

        return international ? null : Error.Validation(EuropeanIdentifier.ProfileRequiredMessage(), EuropeanIdentifier.ProfileRequiredCode);
    }

    /// <summary>
    /// Whether the author may put people without an account on a route at all.
    /// </summary>
    /// <param name="invited">How many the route has.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public Error? CheckInviting(int invited)
    {
        if (invited == 0)
        {
            return null;
        }

        if (organization.Access == OrganizationAccess.Guest)
        {
            return Error.Forbidden(Texts.T("Запрошувати підписантів без облікового запису можуть лише працівники організації."));
        }

        return options.Value.Enabled
            ? null
            : Error.Conflict(Texts.T("Підписання без облікового запису вимкнено. Приберіть зовнішніх підписантів із маршруту або зверніться до адміністратора."), OffCode);
    }

    /// <summary>
    /// Whether the author may send letters with invitations now.
    /// </summary>
    /// <param name="letters">How many.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckSendingAsync(int letters, CancellationToken cancellationToken)
    {
        if (letters == 0)
        {
            return null;
        }

        if (CheckInviting(letters) is { } refused)
        {
            return refused;
        }

        if (!emails.IsEnabled)
        {
            return new Error(EmailOptions.UnavailableCode, Texts.T("Кабінет зараз не може надсилати листи, тому запросити зовнішнього підписанта не вийде. Зверніться до адміністратора."), ErrorType.Unavailable);
        }

        var today = DayOf(timeProvider.GetUtcNow());
        var sent = db.Set<ExternalInvitation>().AsNoTracking().Where(i => i.LetterDay == today);
        var me = currentUser.Id;
        if (await sent.Where(i => i.InvitedById == me).SumAsync(static i => i.LettersOfDay, cancellationToken) + letters > limits.Value.ExternalInvitations)
        {
            return TooMany(Texts.T("Сьогодні Ви надіслали забагато запрошень зовнішнім підписантам. Спробуйте завтра."));
        }

        return await sent.SumAsync(static i => i.LettersOfDay, cancellationToken) + letters > options.Value.InvitationsPerOrganizationPerDay
            ? TooMany(Texts.T("Сьогодні організація надіслала забагато запрошень зовнішнім підписантам. Спробуйте завтра."))
            : null;
    }

    /// <summary>
    /// Brings the invitations of a document in line with it: ends those of an earlier sending, invites whoever the open
    /// stage waits for (like the members of a stage, who are told as it opens), and sends the letters that have not gone
    /// yet. Doing it again changes nothing.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SettleAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.InvitedSigners).FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null)
        {
            return;
        }

        var invitations = await db.Set<ExternalInvitation>().Where(i => i.DocumentId == documentId).ToListAsync(cancellationToken);
        if (invitations.Count == 0 && document.InvitedSigners.Count == 0)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var ended in invitations.Where(i => i.IsLive && !(i.SentAt == document.SubmittedAt && IsAwaited(document, i.InvitedSignerId))))
        {
            ended.End(ExternalInvitationState.Revoked, now);
            Record(AuditActions.ExternalInvitationRevoked, document, ended.InvitedSignerId);
        }

        if (options.Value.Enabled && document is { Status: DocumentStatus.InSigning, SubmittedAt: { } sentAt })
        {
            var missing = document.InvitedSigners.Where(s => s.Status == SignerStatus.Pending && s.WaitingSince is not null && !invitations.Exists(i => i.InvitedSignerId == s.Id && i.SentAt == sentAt));
            foreach (var signer in missing)
            {
                db.Set<ExternalInvitation>().Add(new ExternalInvitation(documentId, signer.Id, sentAt, document.AuthorId, NewCode(), now, EndOf(now), DayOf(now)));
                Record(AuditActions.ExternalInvited, document, signer.Id);
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Another delivery of the same message made them a moment earlier, and sends their letters.
            db.DiscardChanges();
            audit.Discard();
            return;
        }

        await SendLettersAsync(document, cancellationToken);
    }

    /// <summary>
    /// Gives an invitation a new code; its letter follows the save (<see cref="SendLettersAsync"/>).
    /// </summary>
    /// <param name="invitation">The invitation.</param>
    public void Renew(ExternalInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        var now = timeProvider.GetUtcNow();
        invitation.Renew(NewCode(), EndOf(now), DayOf(now));
    }

    /// <summary>
    /// Whether one more letter of an invitation may go today.
    /// </summary>
    /// <param name="invitation">The invitation.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public bool MaySend(ExternalInvitation invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        return invitation.MaySend(DayOf(timeProvider.GetUtcNow()));
    }

    /// <summary>
    /// Queues the letters whose codes wait, and forgets the codes.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SendLettersAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var waiting = await db.Set<ExternalInvitation>()
            .Where(i => i.DocumentId == document.Id && i.PendingCode != null && (i.State == ExternalInvitationState.Pending || i.State == ExternalInvitationState.Identified))
            .ToListAsync(cancellationToken);
        if (waiting.Count == 0 || !emails.IsEnabled)
        {
            return;
        }

        var author = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == document.AuthorId, cancellationToken);
        var here = organization.Require();
        var letters = new List<EmailMessage>();
        foreach (var invitation in waiting)
        {
            if (document.FindInvited(invitation.InvitedSignerId) is { } signer)
            {
                var code = new InvitationCode(here.Code, _protector.Unprotect(invitation.PendingCode!));
                letters.Add(ExternalLetters.Invitation(signer, code, here.Name, author?.FullName ?? string.Empty, document.RegistrationNumber, invitation.ExpiresAt, emailOptions.Value.SiteUrl));
            }

            invitation.LetterQueued(timeProvider.GetUtcNow());
        }

        // The letter first: a save lost after it sends the same code once more, never a code nobody got.
        await emails.SendAsync(letters, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Queues the letter that reminds an invited person of the deadline, unless they are not waited for any more, the deadline is another
    /// one or its day is over. The code is known to nobody but the person, so the letter leads to the one they have.
    /// </summary>
    /// <param name="due">What to remind of.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RemindAsync(ExternalSignerDeadlineDue due, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(due);
        var now = timeProvider.GetUtcNow();
        if (!options.Value.Enabled || !emails.IsEnabled || DayOf(now) != due.Day)
        {
            return;
        }

        var invitation = await db.Set<ExternalInvitation>().AsNoTracking().FirstOrDefaultAsync(i => i.Id == due.InvitationId, cancellationToken);

        // A letter with a new code went, or is about to go, since the reminder was decided on.
        if (invitation is not { IsLive: true, PendingCode: null, LetterAt: { } letterAt } || invitation.ExpiresAt <= now || DayOf(letterAt) == due.Day)
        {
            return;
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.InvitedSigners).FirstOrDefaultAsync(d => d.Id == due.DocumentId, cancellationToken);
        if (document is null
            || document.SubmittedAt != invitation.SentAt
            || !IsAwaited(document, invitation.InvitedSignerId)
            || document.FindInvited(invitation.InvitedSignerId) is not { } signer
            || signer.DueAt != due.DueAt)
        {
            return;
        }

        var author = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == document.AuthorId, cancellationToken);
        var letter = ExternalLetters.Reminder(signer, organization.Require().Name, author?.FullName ?? string.Empty, document.RegistrationNumber, (due.DueAt, due.DueAt < now), invitation.ExpiresAt, emailOptions.Value.SiteUrl);
        await emails.SendAsync([letter], cancellationToken);
    }

    /// <summary>
    /// Writes an audit entry about an invited person.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="document">The document.</param>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    public void Record(string action, Document document, Guid invitedSignerId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var name = document.FindInvited(invitedSignerId)?.Name;
        audit.Add(action, nameof(Document), document.Id.ToString(), name is null ? document.RegistrationNumber : $"{document.RegistrationNumber}: {name}");
    }

    /// <summary>
    /// Whether the document waits, or will wait, for a decision of an invited person.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    /// <returns><see langword="true"/> while it does.</returns>
    internal static bool IsAwaited(Document document, Guid invitedSignerId)
        => document.Status == DocumentStatus.InSigning && document.FindInvited(invitedSignerId) is { Status: SignerStatus.Pending };

    /// <summary>
    /// The refusal of too many letters: until the next day.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The error.</returns>
    private static Error TooMany(string message) => new(LimitCode, message, ErrorType.TooManyRequests) { RetryAfter = TimeSpan.FromHours(1) };

    /// <summary>
    /// The day in Kyiv.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The day.</returns>
    private static DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).DateTime);

    /// <summary>
    /// The end of an invitation made now.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns>The end.</returns>
    private DateTimeOffset EndOf(DateTimeOffset moment) => moment.AddDays(options.Value.InvitationDays);

    /// <summary>
    /// Makes a code.
    /// </summary>
    /// <returns>Its hash, and itself encrypted.</returns>
    private (string Hash, string Encrypted) NewCode()
    {
        var secret = InvitationCode.Create();
        return (InvitationCode.HashOf(secret), _protector.Protect(secret));
    }
}
