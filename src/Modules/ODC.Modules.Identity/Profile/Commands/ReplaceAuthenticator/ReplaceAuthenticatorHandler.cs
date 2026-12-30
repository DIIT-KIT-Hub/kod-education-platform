using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;

/// <summary>
/// Takes the new authenticator's key with its first code: the key, new recovery codes, a new security stamp (the other
/// sign-ins end, this one goes on: the endpoint re-issues its tokens), the audit entry and the notice to the owner in one
/// save. A wrong code counts toward the lockout and leaves the token in force for another try.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="drafts">Reads the token.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="fresh">Keeps a sign-in on a new device from ending those of earlier ones.</param>
internal sealed class ReplaceAuthenticatorHandler(
    ProfileAccount account,
    IIdentityService identity,
    AuthenticatorDrafts drafts,
    TimeProvider timeProvider,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    FreshSignIns fresh) : IRequestHandler<ReplaceAuthenticatorCommand, Result<IReadOnlyList<string>>>
{
    /// <summary>
    /// The error code of a token that opens nothing (too late, used, or the account changed since).
    /// </summary>
    public const string ExpiredCode = "authenticator_draft_expired";

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<string>>> HandleAsync(ReplaceAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await fresh.FindRefusalAsync(null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (drafts.Read(request.Token, user.Id) is not { } draft)
        {
            return Expired();
        }

        var (outcome, codes) = await identity.ReplaceAuthenticatorAsync(user, new AuthenticatorReplacement(draft.Key, request.Code, draft.StampFingerprint), () =>
        {
            audit.Add(AuditActions.AuthenticatorReplaced, nameof(User), user.Id.ToString());
            if (outbox.IsEnabled)
            {
                outbox.Enqueue(AccountSecurityEmails.AuthenticatorConnected(user, replaced: true, emailOptions.Value.SiteUrl));
            }
        });
        switch (outcome)
        {
            case AuthenticatorReplacementOutcome.Replaced:
                return Result<IReadOnlyList<string>>.Success(codes);
            case AuthenticatorReplacementOutcome.WrongCode:
                await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код нового автентифікатора", cancellationToken);
                return StepUpRefusal.Of(user, timeProvider.GetUtcNow());
            default:
                return Expired();
        }
    }

    /// <summary>
    /// The refusal of a token that opens nothing.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Expired()
        => Error.Conflict(Texts.T("Час на підключення минув або обліковий запис змінився. Почніть заміну автентифікатора спочатку."), ExpiredCode);
}
