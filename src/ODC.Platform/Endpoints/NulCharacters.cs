using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Refuses a request whose values hold the character U+0000 (ZAP D1): PostgreSQL cannot store it in text, so such a
/// value used to fail at the database with 500 — even on the anonymous sign-in. The filter of the <c>/api/v1</c> group
/// checks every value an endpoint binds from the request before the handler runs: route and query values, JSON bodies
/// and form models (their text, nested records and lists) and the names of uploaded files; services and the request's
/// own objects are skipped. The answer is 400 with the code <see cref="ErrorCode"/>. A converter of every JSON string
/// would do the same for bodies, but it would turn every string of the OpenAPI document into an untyped schema.
/// </summary>
public static class NulCharacters
{
    /// <summary>
    /// The error code of the refusal.
    /// </summary>
    public const string ErrorCode = "invalid_characters";

    /// <summary>
    /// How deep nested values are walked.
    /// </summary>
    private const int MaxDepth = 8;

    /// <summary>
    /// The readable properties of the walked types.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Properties = new();

    /// <summary>
    /// The error of the refusal.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Refusal() => Error.Validation(Texts.T("Запит містить недопустимі символи."), ErrorCode);

    /// <summary>
    /// The endpoint filter factory: checks the parameters bound from the request, or adds nothing when there are none.
    /// </summary>
    /// <param name="context">The endpoint.</param>
    /// <param name="next">The next filter.</param>
    /// <returns>The filter.</returns>
    public static EndpointFilterDelegate Filter(EndpointFilterFactoryContext context, EndpointFilterDelegate next)
        => BoundArguments.Check(context, next, static value => Contains(value, 0) ? Refusal().ToProblem() : null);

    /// <summary>
    /// Whether a value holds U+0000 anywhere a request could have put it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="depth">How deep the walk is.</param>
    /// <returns>The result.</returns>
    public static bool Contains(object? value, int depth)
    {
        switch (value)
        {
            case null:
                return false;
            case string text:
                return text.Contains('\0', StringComparison.Ordinal);
            case IFormFile file:
                return Contains(file.FileName, depth) || Contains(file.Name, depth);
            case IDictionary dictionary when depth < MaxDepth:
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (Contains(entry.Key, depth + 1) || Contains(entry.Value, depth + 1))
                    {
                        return true;
                    }
                }

                return false;
            case IEnumerable items when depth < MaxDepth:
                foreach (var item in items)
                {
                    if (Contains(item, depth + 1))
                    {
                        return true;
                    }
                }

                return false;
        }

        // Only the contracts of this application are walked (records and classes of request values of its assemblies).
        var type = value.GetType();
        if (depth >= MaxDepth || !BoundArguments.IsContract(type))
        {
            return false;
        }

        foreach (var property in Properties.GetOrAdd(type, BoundArguments.Readable))
        {
            if (Contains(property.GetValue(value), depth + 1))
            {
                return true;
            }
        }

        return false;
    }
}
