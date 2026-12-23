using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.Shared.Identity;

/// <summary>
/// The one refusal of a change that needs a fresh confirmation with a second factor (audit AUTH-01): the pipeline gives it
/// for the requests marked <see cref="RequiresStepUpAttribute"/>, a handler for a request that needs the confirmation only
/// for some of its objects (review SF-2: a unit is a whole organization only at the root of the structure).
/// </summary>
public static class FreshConfirmation
{
    /// <summary>
    /// Asks whether the person confirmed lately that it is them.
    /// </summary>
    /// <param name="stepUp">The confirmations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal (403 <c>step_up_required</c>, on which the client asks for the code and sends the request
    /// again), or <see langword="null"/> while a confirmation is in force.</returns>
    public static async Task<Error?> RefusalAsync(this IStepUp stepUp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stepUp);
        return await stepUp.IsConfirmedAsync(cancellationToken)
            ? null
            : new Error(RequiresStepUpAttribute.ErrorCode, Texts.T("Підтвердьте, що це Ви: введіть код із застосунку-автентифікатора або скористайтеся ключем доступу."), ErrorType.Forbidden);
    }
}
