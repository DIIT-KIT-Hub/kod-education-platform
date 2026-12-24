using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ODC.Modules.Documents.DocumentTypes.Persistence;

/// <summary>
/// Keeps a list of field definitions or values in a <c>jsonb</c> column. A list is replaced whole and never changed in
/// place, so its snapshot is the list itself.
/// </summary>
internal static class DocumentFieldsJson
{
    /// <summary>
    /// How the lists are written: names in camel case, enums by name.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Maps the list to a <c>jsonb</c> column that is never empty (<c>[]</c> for no items).
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="property">The property.</param>
    public static void HasJsonList<T>(this PropertyBuilder<IReadOnlyList<T>> property)
        => property
            .HasColumnType("jsonb")
            .HasConversion(
                static list => Write(list),
                static text => Read<T>(text),
                new ValueComparer<IReadOnlyList<T>>(
                    static (left, right) => AreEqual(left, right),
                    static list => HashOf(list),
                    static list => list));

    /// <summary>
    /// Writes a list.
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="list">The list.</param>
    /// <returns>The JSON.</returns>
    private static string Write<T>(IReadOnlyList<T> list) => JsonSerializer.Serialize(list, Options);

    /// <summary>
    /// Reads a list.
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="text">The JSON.</param>
    /// <returns>The list.</returns>
    private static List<T> Read<T>(string text) => JsonSerializer.Deserialize<List<T>>(text, Options) ?? [];

    /// <summary>
    /// Whether two lists hold the same items in the same order.
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="left">One list.</param>
    /// <param name="right">The other list.</param>
    /// <returns>Whether they do.</returns>
    private static bool AreEqual<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right)
        => left is null || right is null ? ReferenceEquals(left, right) : left.SequenceEqual(right);

    /// <summary>
    /// The hash of a list.
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="list">The list.</param>
    /// <returns>The hash.</returns>
    private static int HashOf<T>(IReadOnlyList<T> list) => list.Aggregate(0, static (hash, item) => HashCode.Combine(hash, item));
}
