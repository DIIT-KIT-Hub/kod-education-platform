using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

/// <summary>
/// Signs in with a passkey: the challenge of this browser is used up, Identity checks the signature, the origin, the
/// host and that the device verified the person, and the sign-in completes at once, since a verified passkey is two
/// factors (<see cref="SignInFlow.CompleteWithPasskeyAsync"/>). Nothing here can be guessed, so a failure counts toward
/// no lock, and a lock of the second factor somebody else caused does not stop the owner. Every refusal answers alike.
/// </summary>
/// <param name="passkeys">Checks the answer.</param>
/// <param name="ceremonies">The challenge this browser was given.</param>
/// <param name="flow">The shared sign-in steps.</param>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SignInWithPasskeyHandler(
    IPasskeyHandler<User> passkeys,
    PasskeyCeremonies ceremonies,
    SignInFlow flow,
    IHttpContextAccessor httpContextAccessor,
    IAuditLogger audit,
    ILogger<SignInWithPasskeyHandler> logger) : IRequestHandler<SignInWithPasskeyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SignInWithPasskeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await ceremonies.TakeAsync(PasskeyCeremony.SignIn, Guid.Empty, cancellationToken) is not { } state)
        {
            return Failed();
        }

        var assertion = await passkeys.PerformAssertionAsync(new PasskeyAssertionContext
        {
            HttpContext = httpContextAccessor.HttpContext!,
            CredentialJson = request.Credential,
            AssertionState = state,
        });
        if (assertion.Failure?.InnerException is OperationCanceledException)
        {
            // The check was cut off and decided nothing; a refusal is audited though the client is gone (review R1-C01).
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (!assertion.Succeeded)
        {
            LogRefused(logger, assertion.Failure.Message);
            await audit.WriteAsync(AuditActions.SignInFailed, null, null, "Ключ доступу не прийнято", cancellationToken);
            return Failed();
        }

        var user = assertion.User;
        if (await flow.CompleteWithPasskeyAsync(user, assertion.Passkey, request.RememberMe))
        {
            return Result.Success();
        }

        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, user.IsActive ? "Ключ доступу не прийнято" : "Обліковий запис заблоковано", cancellationToken);
        return Failed();
    }

    /// <summary>
    /// The answer to every refused passkey.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Failed()
        => Error.Validation(Texts.T("Не вдалося увійти з ключем доступу. Спробуйте ще раз або увійдіть із паролем."), PasskeyCeremonies.FailedCode);

    /// <summary>
    /// Logs why Identity refused an answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">The reason.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A passkey was refused at the sign-in: {Reason}")]
    private static partial void LogRefused(ILogger logger, string reason);
}
