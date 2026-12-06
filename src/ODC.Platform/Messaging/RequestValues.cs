using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace ODC.Platform.Messaging;

/// <summary>
/// The values of a request that may go into the log: identifiers, enums, numbers, flags and moments as they are, and the
/// number of items of a list (<c>SignerIds.Count</c>). Text, files and nested objects are left out: they may hold
/// passwords, codes, personal data or a document.
/// </summary>
internal static class RequestValues
{
    /// <summary>
    /// The readable properties of each request type, found once.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Properties = new();

    /// <summary>
    /// Reads the safe values of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The values by property name.</returns>
    public static IReadOnlyDictionary<string, object?> Of(object request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in Properties.GetOrAdd(request.GetType(), ReadableProperties))
        {
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (IsScalar(type))
            {
                values[property.Name] = property.GetValue(request);
            }
            else if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type) && property.GetValue(request) is ICollection items)
            {
                values[property.Name + ".Count"] = items.Count;
            }
        }

        return values;
    }

    /// <summary>
    /// The public readable properties of a type (no indexers).
    /// </summary>
    /// <param name="type">The request type.</param>
    /// <returns>The properties.</returns>
    private static PropertyInfo[] ReadableProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetMethod?.IsPublic == true)
            .ToArray();

    /// <summary>
    /// Whether a value of this type says nothing about a person or a secret by itself.
    /// </summary>
    /// <param name="type">The type (not nullable).</param>
    /// <returns>True for identifiers, enums, numbers, flags and moments.</returns>
    private static bool IsScalar(Type type) =>
        type.IsEnum
        || type == typeof(Guid)
        || type == typeof(bool)
        || type == typeof(int)
        || type == typeof(long)
        || type == typeof(decimal)
        || type == typeof(double)
        || type == typeof(DateTimeOffset)
        || type == typeof(DateOnly);
}
