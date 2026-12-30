using System.Text.Json;
using System.Text.Json.Serialization;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// How the query of an export, the choices of an import and its report are written: strictly read, so parameters another
/// version wrote end a job instead of meaning something else.
/// </summary>
internal static class JobJson
{
    /// <summary>
    /// How many problems of a report are kept; the first ones say what to correct.
    /// </summary>
    public const int MaxProblems = 1000;

    /// <summary>
    /// The options of reading and writing.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        IgnoreReadOnlyProperties = true,
        NumberHandling = JsonNumberHandling.Strict,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Writes a value.
    /// </summary>
    /// <typeparam name="T">Its type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The JSON.</returns>
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>
    /// Reads a value.
    /// </summary>
    /// <typeparam name="T">Its type.</typeparam>
    /// <param name="json">The JSON.</param>
    /// <returns>The value.</returns>
    /// <exception cref="JsonException">The JSON is not of this type.</exception>
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("The JSON holds no value.");

    /// <summary>
    /// Writes a report with at most <see cref="MaxProblems"/> problems.
    /// </summary>
    /// <param name="outcome">The outcome of an import.</param>
    /// <returns>The JSON.</returns>
    public static string WriteReport(ImportOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return Write(outcome.Problems.Count > MaxProblems ? outcome with { Problems = [.. outcome.Problems.Take(MaxProblems)] } : outcome);
    }

    /// <summary>
    /// Reads a report.
    /// </summary>
    /// <param name="json">The JSON, if there is one.</param>
    /// <returns>The report, or <see langword="null"/> when there is none or it does not read.</returns>
    public static ImportOutcome? ReadReport(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return Read<ImportOutcome>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
