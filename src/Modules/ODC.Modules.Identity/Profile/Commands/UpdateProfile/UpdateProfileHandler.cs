using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfile;

/// <summary>
/// Saves the phone number of anyone and the personal data only when allowed. A change of the e-mail asks for the current
/// authenticator code first; that check may read the account again (a parallel attempt, an administrator's change), so
/// the whole change is decided and made afterwards on the account as the database holds it, and made again on it when
/// its save loses a race (<see cref="IIdentityService.UpdateAsync(User, Func{Task{Result}})"/>, review R1-Y04: the values
/// were decided before the check and written over whatever it read). Both are saved only while the sign-in of the request
/// stands (review R1-A02). Whether the new address is taken is asked only after a right code and answered by the rule of the
/// user card (<see cref="AccountAddresses"/>, review SF-1): a stolen session learned without any code who has an account in
/// the cabinet, and nothing counted or recorded it.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the former address with the change.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="activationRequests">The activation requests (closed when the address changes).</param>
/// <param name="addresses">What a typed address tells of the accounts elsewhere.</param>
/// <param name="accessScope">The administration scopes.</param>
internal sealed class UpdateProfileHandler(
    ProfileAccount account,
    IIdentityService identity,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    IActivationRequests activationRequests,
    AccountAddresses addresses,
    IAccessScope accessScope) : IRequestHandler<UpdateProfileCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var update = request.Changes;
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var lastName = update.LastName ?? user.LastName;
        var firstName = update.FirstName ?? user.FirstName;
        var middleName = update.MiddleName ?? user.MiddleName;
        var email = update.Email is null ? user.Email! : EmailAddress.Normalize(update.Email);
        if (email is null)
        {
            return Error.Validation(EmailAddress.Refusal(update.Email));
        }

        var personalDataChanged = !string.Equals(lastName.Trim(), user.LastName, StringComparison.Ordinal)
            || !string.Equals(firstName.Trim(), user.FirstName, StringComparison.Ordinal)
            || !string.Equals(string.IsNullOrWhiteSpace(middleName) ? null : middleName.Trim(), user.MiddleName, StringComparison.Ordinal)
            || !string.Equals(email, user.Email, StringComparison.Ordinal);
        if (!personalDataChanged)
        {
            return await DomainErrors.RunGuardedAsync(() => identity.UpdateAsync(user, () =>
            {
                user.UpdatePersonalData(user.LastName, user.FirstName, user.MiddleName, update.PhoneNumber);
                return Task.FromResult(Result.Success());
            }));
        }

        if (!await account.CanEditPersonalDataAsync(await account.GetPositionsAsync(cancellationToken), cancellationToken))
        {
            return Error.Forbidden(Texts.T("ПІБ та електронну пошту змінює адміністратор Вашої організації або відділ кадрів."));
        }

        // The e-mail is the sign-in name and the address of the activation codes: a stolen session must not move it.
        var steppedUp = false;
        if (!string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            if (!await identity.VerifyAuthenticatorCodeAsync(user, update.AuthenticatorCode ?? string.Empty))
            {
                await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (зміна пошти)", cancellationToken);
                return StepUpRequired();
            }

            // Without the right code a free and a taken address answer alike; with it, as on the card of a user.
            var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
            if (await addresses.CheckIsFreeAsync(email, scope, "Зміна власної пошти в профілі", cancellationToken) is { } taken)
            {
                return taken;
            }

            steppedUp = true;
        }

        var saved = await DomainErrors.RunGuardedAsync(() => identity.UpdateAsync(user, async () =>
        {
            // Decided on the account as it is now: after the check of the code, and again after a lost race (review
            // R1-Y04). The notice and the audit entry of a former attempt go, the attempt adds its own (review R1-Z02).
            outbox.Discard();
            audit.Discard();
            var previous = user.Email;
            var previousConfirmed = user.EmailConfirmed;
            var emailChanged = !string.Equals(email, previous, StringComparison.OrdinalIgnoreCase);
            if (emailChanged && !steppedUp)
            {
                // The address changed meanwhile (an administrator): keeping the one the request saw moves it, which only the
                // authenticator's code allows.
                return StepUpRequired();
            }

            // A new address is unproven until the owner confirms it with the code e-mailed to it (review R1-X01).
            user.ChangeEmail(email);
            user.UpdatePersonalData(update.LastName ?? user.LastName, update.FirstName ?? user.FirstName, update.MiddleName ?? user.MiddleName, update.PhoneNumber);
            audit.Add(AuditActions.UserUpdated, nameof(User), user.Id.ToString(), $"Змінено {email} (профіль)");
            if (emailChanged && previous is not null && outbox.IsEnabled)
            {
                // The notice to the former address is written by the save of the change itself (review R4-Q03): never a
                // change without its notice (a process that dies after the commit), never a notice of a change refused.
                // An address the owner proved learns the person and the new one; one nobody proved is told without them
                // (reviews R1-X01, R1-Y02).
                outbox.Enqueue(AccountEmails.EmailChanged(user, previous, emailOptions.Value.SiteUrl, previousConfirmed));
            }

            // A code e-mailed to the former address opens nothing once it is no longer the account's (review R1-W01):
            // closed by one statement in the transaction of this change (review R1-X02).
            await activationRequests.CloseForChangedEmailAsync(user, previous, cancellationToken);
            return Result.Success();
        }));

        if (!saved.IsSuccess)
        {
            outbox.Discard();
            audit.Discard();
        }

        return saved;
    }

    /// <summary>
    /// The refusal of an e-mail change without the current authenticator code: a 400, unlike the pipeline's 403 of the same
    /// code, since the code travels with this very request.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error StepUpRequired()
        => Error.Validation(Texts.T("Щоб змінити електронну пошту, введіть поточний код із застосунку-автентифікатора."), RequiresStepUpAttribute.ErrorCode);
}
