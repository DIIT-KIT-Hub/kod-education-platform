using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The refusals of the protocol; the code of most is the <c>scimType</c> of RFC 7644, §3.12.
/// </summary>
internal static class ScimErrors
{
    /// <summary>A body that is not what the protocol describes.</summary>
    public const string InvalidSyntax = "invalidSyntax";

    /// <summary>A value that is missing or cannot be taken.</summary>
    public const string InvalidValue = "invalidValue";

    /// <summary>A path of a PATCH nobody knows.</summary>
    public const string InvalidPath = "invalidPath";

    /// <summary>A filter other than the three the cabinet understands.</summary>
    public const string InvalidFilter = "invalidFilter";

    /// <summary>A removal without a path.</summary>
    public const string NoTarget = "noTarget";

    /// <summary>An attribute that is read only or required.</summary>
    public const string Mutability = "mutability";

    /// <summary>The account changed since the version the request names.</summary>
    public const string Precondition = "precondition_failed";

    /// <summary>
    /// The codes told as <c>scimType</c>.
    /// </summary>
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        InvalidSyntax,
        InvalidValue,
        InvalidPath,
        InvalidFilter,
        NoTarget,
        Mutability,
        ProvisioningCodes.Uniqueness,
    };

    /// <summary>
    /// The <c>scimType</c> of a refusal: every other rule of the cabinet a value breaks is an invalid value.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The type, or <see langword="null"/> where the protocol has none.</returns>
    public static string? TypeOf(Error error)
    {
        if (Types.Contains(error.Code))
        {
            return error.Code;
        }

        return error.Type == ErrorType.Validation ? InvalidValue : null;
    }

    /// <summary>
    /// Refuses a body that is not what the protocol describes.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Syntax()
        => Error.Validation(Texts.T("Тіло запиту не відповідає протоколу SCIM 2.0."), InvalidSyntax);

    /// <summary>
    /// Refuses the value of an attribute.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The error.</returns>
    public static Error Value(string attribute)
        => Error.Validation(Texts.T("Значення атрибута {0} відсутнє або неправильне.", attribute), InvalidValue);

    /// <summary>
    /// Refuses a path.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Path()
        => Error.Validation(Texts.T("Кабінет не знає атрибута за цим шляхом."), InvalidPath);

    /// <summary>
    /// Refuses the change of an attribute that is read only, or the removal of a required one.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The error.</returns>
    public static Error ReadOnly(string attribute)
        => Error.Validation(Texts.T("Атрибут {0} не можна змінити або вилучити.", attribute), Mutability);
}
