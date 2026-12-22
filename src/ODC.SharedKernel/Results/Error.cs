using ODC.SharedKernel.Localization;

namespace ODC.SharedKernel.Results;

/// <summary>
/// Describes why an operation failed. <see cref="Message"/> is user-facing (in the interface language of the request).
/// </summary>
/// <param name="Code">A stable machine-readable code.</param>
/// <param name="Message">The user-facing message.</param>
/// <param name="Type">The error category.</param>
public sealed record Error(string Code, string Message, ErrorType Type)
{
    /// <summary>
    /// Gets when to try again (the header <c>Retry-After</c> of a 429 or 503), or <see langword="null"/> when it is not known.
    /// </summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>
    /// Creates a validation error.
    /// </summary>
    /// <param name="message">The user-facing message.</param>
    /// <param name="code">The machine-readable code.</param>
    /// <returns>The error.</returns>
    public static Error Validation(string message, string code = "validation") => new(code, message, ErrorType.Validation);

    /// <summary>
    /// Creates a not-found error.
    /// </summary>
    /// <param name="message">The user-facing message (a generic one when omitted).</param>
    /// <returns>The error.</returns>
    public static Error NotFound(string? message = null) => new("not_found", message ?? Texts.T("Запис не знайдено."), ErrorType.NotFound);

    /// <summary>
    /// Creates a forbidden error.
    /// </summary>
    /// <param name="message">The user-facing message (a generic one when omitted).</param>
    /// <returns>The error.</returns>
    public static Error Forbidden(string? message = null) => new("forbidden", message ?? Texts.T("У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."), ErrorType.Forbidden);

    /// <summary>
    /// Creates a conflict error.
    /// </summary>
    /// <param name="message">The user-facing message.</param>
    /// <param name="code">The machine-readable code.</param>
    /// <returns>The error.</returns>
    public static Error Conflict(string message, string code = "conflict") => new(code, message, ErrorType.Conflict);

    /// <summary>
    /// The error of a change another request made first (an optimistic concurrency token): 409 <c>concurrency</c>.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Concurrency() => Conflict(Texts.T("Дані щойно змінив інший користувач. Оновіть сторінку та спробуйте ще раз."), "concurrency");

    /// <summary>
    /// The error of a row another request wrote first (a unique key): 409 <c>duplicate</c>.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Duplicate() => Conflict(Texts.T("Такий запис щойно додали. Оновіть сторінку та перевірте."), "duplicate");

    /// <summary>
    /// Creates an unauthorized error.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unauthorized() => new("unauthorized", Texts.T("Увійдіть, щоб продовжити."), ErrorType.Unauthorized);
}
