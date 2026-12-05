using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Activation;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth;

/// <summary>
/// The password step of a sign-in. Unknown accounts, wrong passwords and locked-out accounts get the same answer, so
/// the endpoint does not reveal which e-mails exist (OWASP ASVS 2.2.1 / 3.2). The second factor is mandatory: success
/// only opens the two-factor (or enrolment) step.
/// </summary>
public static class SignIn
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Email">The e-mail.</param>
    /// <param name="Password">The password.</param>
    /// <param name="RememberMe">Whether the sign-in survives the browser session.</param>
    [NoPermission("A step of the sign-in or of the own account.")]
    public sealed record Command(string? Email, string? Password, bool RememberMe) : ICommand<Result<LoginResponse>>;

    /// <summary>
    /// Verifies the password. Wrong passwords slow down their source (<see cref="SignInThrottle"/>) instead of locking the
    /// account, so nobody can keep somebody else's account locked; only guessing from everywhere locks it for a while.
    /// </summary>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="audit">The audit logger.</param>
    /// <param name="flow">The shared sign-in steps.</param>
    /// <param name="throttle">The wrong password counters.</param>
    /// <param name="currentUser">The request (the client's address).</param>
    internal sealed class Handler(
        SignInManager<User> signInManager,
        UserManager<User> userManager,
        IAuditLogger audit,
        SignInFlow flow,
        SignInThrottle throttle,
        ICurrentUser currentUser) : IRequestHandler<Command, Result<LoginResponse>>
    {
        /// <inheritdoc />
        public async Task<Result<LoginResponse>> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var email = request.Email?.Trim() ?? string.Empty;
            var password = request.Password ?? string.Empty;
            var source = currentUser.IpAddress;

            // Counted by the typed address whether or not it exists, so the wait reveals nothing.
            if (throttle.Wait(email, source) is { } wait)
            {
                return SignInThrottle.Delayed(wait);
            }

            var user = email.Length == 0 ? null : await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                // Spend comparable time to avoid revealing which e-mails exist.
                _ = userManager.PasswordHasher.HashPassword(new User("timing@odc.local", "-", "-", null), password);
                throttle.RecordPasswordFailure(email, source);

                // Not the typed text itself (it is sometimes a password typed into the wrong field): a short hash still
                // tells repeated attempts at one address apart.
                var typed = "sha256:" + AccountActivationService.HashEmail(userManager.NormalizeEmail(email))[..16];
                await audit.WriteAsync(AuditActions.SignInFailed, null, typed, "Невідомий обліковий запис", cancellationToken);
                return Error.Validation(SignInFlow.GenericError);
            }

            if (user.AwaitsActivation)
            {
                // No password to check: Identity would answer at once, which tells such accounts apart; hash anyway.
                _ = userManager.PasswordHasher.HashPassword(user, password);
            }

            var result = await signInManager.PasswordSignInAsync(user, password, request.RememberMe, lockoutOnFailure: false);
            if (result.RequiresTwoFactor || result.Succeeded)
            {
                throttle.Forget(email, source);
                return new LoginResponse(user.TwoFactorEnabled ? LoginResponse.TwoFactor : LoginResponse.Setup);
            }

            if (result.IsLockedOut)
            {
                // Identity reports a lockout before checking the password: answering differently would reveal the account
                // and let a locked-out attacker keep testing passwords. Hash anyway so the timing matches.
                _ = userManager.PasswordHasher.HashPassword(user, password);
                throttle.RecordPasswordFailure(email, source);
                await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, "Спроба входу під час блокування", cancellationToken);
                return Error.Validation(SignInFlow.GenericError);
            }

            if (result.IsNotAllowed)
            {
                // A blocked account: say so only to someone who knows the password, and never while it is locked out (no
                // oracle); wrong guesses count like the others.
                if (await userManager.IsLockedOutAsync(user))
                {
                    _ = userManager.PasswordHasher.HashPassword(user, password);
                    throttle.RecordPasswordFailure(email, source);
                    await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, "Спроба входу під час блокування", cancellationToken);
                    return Error.Validation(SignInFlow.GenericError);
                }

                if (await userManager.CheckPasswordAsync(user, password))
                {
                    await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Обліковий запис заблоковано", cancellationToken);
                    return Error.Validation(Texts.T("Обліковий запис заблоковано. Зверніться до адміністратора."));
                }

                await WrongPasswordAsync(user, email, source, "Неправильний пароль (заблокований обліковий запис)", cancellationToken);
                return Error.Validation(SignInFlow.GenericError);
            }

            await WrongPasswordAsync(user, email, source, user.AwaitsActivation ? "Вхід до облікового запису, що чекає активації" : "Неправильний пароль", cancellationToken);
            return Error.Validation(SignInFlow.GenericError);
        }

        /// <summary>
        /// Counts a wrong password and locks the account when the guessing comes from everywhere.
        /// </summary>
        /// <param name="user">The account.</param>
        /// <param name="email">The typed address.</param>
        /// <param name="source">The client's address.</param>
        /// <param name="details">The audit details.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        private async Task WrongPasswordAsync(User user, string email, string? source, string details, CancellationToken cancellationToken)
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, details, cancellationToken);
            if (throttle.RecordPasswordFailure(email, source))
            {
                await flow.LockAsync(user, SignInThrottle.AccountLockout, "Заблоковано: забагато неправильних паролів з різних адрес", cancellationToken);
            }
        }
    }

    /// <summary>
    /// <c>POST /api/v1/auth/login</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPost("login", HandleAsync).AllowAnonymous();

        /// <summary>
        /// Verifies the e-mail and password.
        /// </summary>
        /// <param name="credentials">The credentials.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The next step.</returns>
        private static async Task<Results<Ok<LoginResponse>, ProblemHttpResult>> HandleAsync(LoginRequest credentials, IRequestHandler<Command, Result<LoginResponse>> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(credentials.Email, credentials.Password, credentials.RememberMe), cancellationToken)).ToOk();
    }
}
