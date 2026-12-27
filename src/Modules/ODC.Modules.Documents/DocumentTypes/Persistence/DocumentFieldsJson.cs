using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ODC.Modules.Documents.DocumentTypes.Persistence;

/// <summary>
/// Keeps a list of field definitions or values, or a record, in a <c>jsonb</c> column. Either is replaced whole and never
/// changed in place, so its snapshot is the list or the record itself.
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
    /// Maps the list to a <c>jsonb</c> column that is empty without one, which is not the same as a list of no items.
    /// </summary>
    /// <typeparam name="T">The item.</typeparam>
    /// <param name="property">The property.</param>
    public static void HasOptionalJsonList<T>(this PropertyBuilder<IReadOnlyList<T>?> property)
        => property
            .HasColumnType("jsonb")
            .HasConversion(
                static list => Write(list!),
                static text => Read<T>(text),
                new ValueComparer<IReadOnlyList<T>?>(
                    static (left, right) => AreEqual(left, right),
                    static list => HashOf(list!),
                    static list => list));

    /// <summary>
    /// Maps a record to a <c>jsonb</c> column that is empty without one. Records are compared by their values.
    /// </summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <param name="property">The property to map.</param>
    public static void HasJsonRecord<T>(this PropertyBuilder<T?> property)
        where T : class
        => property
            .HasColumnType("jsonb")
            .HasConversion(static value => WriteRecord(value!), static text => ReadRecord<T>(text));

    /// <summary>
    /// Writes a record.
    /// </summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <param name="record">The record to write.</param>
    /// <returns>The JSON object.</returns>
    private static string WriteRecord<T>(T record)
        where T : class
        => JsonSerializer.Serialize(record, Options);

    /// <summary>
    /// Reads a record.
    /// </summary>
    /// <typeparam name="T">The record.</typeparam>
    /// <param name="text">The JSON object.</param>
    /// <returns>What was read, or <see langword="null"/> for the JSON null.</returns>
    private static T? ReadRecord<T>(string text)
        where T : class
        => JsonSerializer.Deserialize<T>(text, Options);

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
