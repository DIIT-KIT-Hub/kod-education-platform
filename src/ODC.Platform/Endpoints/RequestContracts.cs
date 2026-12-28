using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Holds every request to the data annotations of its contract (<c>[Required]</c>, <c>[MaxLength]</c>, …): the filter of
/// the API checks each value an endpoint binds — JSON bodies and form models with their nested contracts
/// and lists — before the handler runs, and answers 400 <c>validation</c> with the message the domain's
/// <see cref="SharedKernel.Domain.Guard"/> would give, in the language of the request. A number that names no value of an
/// enum (<c>/reactions/99</c>: the framework takes any) is a request that cannot be read, 400 <c>bad_request</c>.
/// <para>
/// The framework's <c>AddValidation()</c> is not used: its source generator sees only the assembly that
/// calls it, so the contracts of the modules were never checked; it also answers in English without a <c>code</c>, and
/// before the filters of the endpoints (the antiforgery token). This filter holds for every module the host takes.
/// </para>
/// <para>
/// A field is named by its <c>[Display]</c> (Ukrainian, translated here). <c>ApiContractTests</c> keeps the
/// contracts to the attributes this class knows (<see cref="IsSupported"/>) on fields they fit (<see cref="Applies"/>), and
/// every enum and flag of a contract nullable, so one that was not sent is seen to be missing (reviews R4-A02, R4-B03).
/// </para>
/// </summary>
public static class RequestContracts
{
    /// <summary>
    /// How deep nested contracts are walked.
    /// </summary>
    private const int MaxDepth = 8;

    /// <summary>
    /// The fields of the walked contracts.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, ContractField[]> Contracts = new();

    /// <summary>
    /// The endpoint filter factory: checks the parameters bound from the request, or adds nothing when there are none.
    /// </summary>
    /// <param name="context">The endpoint.</param>
    /// <param name="next">The next filter.</param>
    /// <returns>The filter.</returns>
    public static EndpointFilterDelegate Filter(EndpointFilterFactoryContext context, EndpointFilterDelegate next)
        => BoundArguments.Check(context, next, static value => Check(value) is { } error ? error.ToProblem() : null);

    /// <summary>
    /// Checks a value bound from a request against its contract.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The first rule it breaks, in the order of the contract's fields, or <see langword="null"/>.</returns>
    public static Error? Check(object? value) => Check(value, 0);

    /// <summary>
    /// Whether the filter has a message for an annotation. Another one needs its message in <see cref="MessageOf"/> first.
    /// </summary>
    /// <param name="attribute">The annotation.</param>
    /// <returns>The result.</returns>
    public static bool IsSupported(ValidationAttribute attribute)
        => attribute is RequiredAttribute or MaxLengthAttribute or MinLengthAttribute or RangeAttribute or EmailAddressAttribute or PhoneAttribute;

    /// <summary>
    /// Whether the filter can apply an annotation to a field of a type (review R4-A02): a length belongs to a text or a
    /// list, an address and a phone number to a text. One on another type would fail every request that holds the field.
    /// </summary>
    /// <param name="attribute">The annotation.</param>
    /// <param name="type">The type of the field.</param>
    /// <returns>The result.</returns>
    public static bool Applies(ValidationAttribute attribute, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return attribute switch
        {
            MaxLengthAttribute or MinLengthAttribute => type == typeof(string) || IsCounted(type),
            EmailAddressAttribute or PhoneAttribute => type == typeof(string),
            _ => true,
        };
    }

    /// <summary>
    /// Finds the annotations of a contract's field: on the parameter of the primary constructor (records) and on the property
    /// (form models).
    /// </summary>
    /// <param name="property">The property.</param>
    /// <typeparam name="TAttribute">The kind of the annotations.</typeparam>
    /// <returns>The annotations.</returns>
    public static IReadOnlyList<TAttribute> AnnotationsOf<TAttribute>(PropertyInfo property)
        where TAttribute : Attribute
    {
        ArgumentNullException.ThrowIfNull(property);
        var parameters = property.DeclaringType!.GetConstructors()
            .SelectMany(static constructor => constructor.GetParameters())
            .Where(parameter => parameter.Name == property.Name && parameter.ParameterType == property.PropertyType);
        return [.. property.GetCustomAttributes<TAttribute>(), .. parameters.SelectMany(static parameter => parameter.GetCustomAttributes<TAttribute>())];
    }

    /// <summary>
    /// Checks a value and what it holds.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="depth">How deep the walk is.</param>
    /// <returns>The first rule it breaks, or <see langword="null"/>.</returns>
    private static Error? Check(object? value, int depth)
    {
        if (value is null or string || depth >= MaxDepth)
        {
            return null;
        }

        if (value is IEnumerable items)
        {
            foreach (var item in items)
            {
                if (Check(item, depth + 1) is { } refused)
                {
                    return refused;
                }
            }

            return null;
        }

        var type = value.GetType();
        if (type.IsEnum)
        {
            return Enum.IsDefined(type, value) ? null : ApiEndpoints.UnreadableRequest();
        }

        if (!BoundArguments.IsContract(type))
        {
            return null;
        }

        foreach (var field in Contracts.GetOrAdd(type, FieldsOf))
        {
            var held = field.Property.GetValue(value);
            foreach (var rule in field.Rules)
            {
                if (!Holds(rule, held))
                {
                    return Error.Validation(MessageOf(rule, field.Name, held));
                }
            }

            if (Check(held, depth + 1) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a type is a list that knows how many elements it holds.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    private static bool IsCounted(Type type)
        => typeof(ICollection).IsAssignableFrom(type)
            || type.GetInterfaces().Append(type).Any(static i => i.IsGenericType
                && (i.GetGenericTypeDefinition() == typeof(ICollection<>) || i.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)));

    /// <summary>
    /// Whether a value follows a rule. An empty identifier counts as a missing one: a form without the field leaves it so,
    /// and <c>[Required]</c> itself never refuses a value type. The elements of a list are counted here: the annotations
    /// throw for one without a <c>Count</c> of its own, and the request ended with 500 (review R4-A02).
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="value">The value.</param>
    /// <returns>The result.</returns>
    private static bool Holds(ValidationAttribute rule, object? value)
        => rule switch
        {
            RequiredAttribute when value is Guid id => id != Guid.Empty,
            MaxLengthAttribute max when value is IEnumerable items and not string => max.Length < 0 || !HoldsMoreThan(items, max.Length),
            MinLengthAttribute min when value is IEnumerable items and not string => min.Length <= 0 || HoldsMoreThan(items, min.Length - 1),
            _ => rule.IsValid(value),
        };

    /// <summary>
    /// Whether a list holds more elements than a number, reading no more of it than that takes.
    /// </summary>
    /// <param name="items">The list.</param>
    /// <param name="number">The number.</param>
    /// <returns>The result.</returns>
    private static bool HoldsMoreThan(IEnumerable items, int number)
    {
        if (items is ICollection counted)
        {
            return counted.Count > number;
        }

        var left = number;
        foreach (var _ in items)
        {
            if (--left < 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The message of a broken rule, in the language of the request.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="field">The Ukrainian name of the field.</param>
    /// <param name="value">The refused value.</param>
    /// <returns>The message.</returns>
    private static string MessageOf(ValidationAttribute rule, string field, object? value)
    {
        var name = Texts.T(field);
        return rule switch
        {
            RequiredAttribute => Texts.T("Поле «{0}» є обов'язковим.", name),
            MaxLengthAttribute max when value is string => Texts.T("Поле «{0}» не може бути довшим за {1} символів.", name, max.Length),
            MaxLengthAttribute max => Texts.T("Кількість елементів у полі «{0}» не може бути більшою за {1}.", name, max.Length),
            MinLengthAttribute min when value is string => Texts.T("Поле «{0}» не може бути коротшим за {1} символів.", name, min.Length),
            MinLengthAttribute min => Texts.T("Кількість елементів у полі «{0}» не може бути меншою за {1}.", name, min.Length),
            RangeAttribute range => Texts.T(
                "Значення поля «{0}» має бути від {1} до {2}.",
                name,
                Convert.ToString(range.Minimum, CultureInfo.InvariantCulture),
                Convert.ToString(range.Maximum, CultureInfo.InvariantCulture)),
            EmailAddressAttribute => EmailAddress.Refusal(value as string),
            PhoneAttribute => Texts.T("Некоректний номер телефону."),
            _ => Texts.T("Поле «{0}» має некоректне значення.", name),
        };
    }

    /// <summary>
    /// Reads the fields of a contract: those with rules, enums and those that may hold a nested contract.
    /// </summary>
    /// <param name="type">The contract.</param>
    /// <returns>The fields.</returns>
    private static ContractField[] FieldsOf(Type type)
        =>
        [
            .. BoundArguments.Readable(type)
                .Select(static property => new ContractField(
                    property,
                    AnnotationsOf<DisplayAttribute>(property) is [{ Name: { } name }, ..] ? name : property.Name,
                    [.. AnnotationsOf<ValidationAttribute>(property).OrderByDescending(static rule => rule is RequiredAttribute)]))
                .Where(static field => field.Rules.Length > 0 || IsChoice(field.Property.PropertyType) || MayHoldContract(field.Property.PropertyType)),
        ];

    /// <summary>
    /// Whether a type is an enum, one that may be left out too.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    private static bool IsChoice(Type type) => (Nullable.GetUnderlyingType(type) ?? type).IsEnum;

    /// <summary>
    /// Whether a value of a type may be a contract or a list that holds some.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    private static bool MayHoldContract(Type type)
        => type != typeof(string) && (BoundArguments.IsContract(type) || typeof(IEnumerable).IsAssignableFrom(type));

    /// <summary>
    /// A field of a contract.
    /// </summary>
    /// <param name="Property">The property.</param>
    /// <param name="Name">The Ukrainian name of the field.</param>
    /// <param name="Rules">The annotations, <c>[Required]</c> first.</param>
    private sealed record ContractField(PropertyInfo Property, string Name, ValidationAttribute[] Rules);
}
