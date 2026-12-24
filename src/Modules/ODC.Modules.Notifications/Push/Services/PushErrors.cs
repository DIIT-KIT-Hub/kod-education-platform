using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// The refusals of the notifications of browsers.
/// </summary>
internal static class PushErrors
{
    /// <summary>The server sends no notifications to browsers.</summary>
    public const string UnavailableCode = "push_unavailable";

    /// <summary>The push service of the browser is not on the list.</summary>
    public const string ServiceCode = "push_service_unknown";

    /// <summary>The keys of the browser are none.</summary>
    public const string KeysCode = "push_keys_invalid";

    /// <summary>One browser too many.</summary>
    public const string LimitCode = "push_limit";

    /// <summary>
    /// The server sends no notifications to browsers.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unavailable() => new(UnavailableCode, Texts.T("Сповіщення в браузері на цьому сервері не налаштовано."), ErrorType.Unavailable);

    /// <summary>
    /// The push service of the browser is not on the list.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error UnknownService() => Error.Validation(Texts.T("Кабінет не працює зі службою сповіщень цього браузера. Спробуйте інший браузер."), ServiceCode);

    /// <summary>
    /// The keys of the browser are none.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error InvalidKeys() => Error.Validation(Texts.T("Браузер надіслав хибні ключі підписки. Оновіть сторінку та спробуйте ще раз."), KeysCode);

    /// <summary>
    /// One browser too many.
    /// </summary>
    /// <param name="limit">The most.</param>
    /// <returns>The error.</returns>
    public static Error TooMany(int limit) => Error.Conflict(Texts.T("Сповіщення вже увімкнено на {0} пристроях — це найбільша кількість. Вимкніть їх на зайвому.", limit), LimitCode);
}
