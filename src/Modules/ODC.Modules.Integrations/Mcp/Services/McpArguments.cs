using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The arguments of a call, checked against the parameters of the tool.
/// </summary>
internal sealed class McpArguments
{
    /// <summary>
    /// The values by the names of their parameters.
    /// </summary>
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="McpArguments"/> class.
    /// </summary>
    private McpArguments()
    {
    }

    /// <summary>
    /// Reads the arguments of a call.
    /// </summary>
    /// <param name="parameters">The parameters of the tool.</param>
    /// <param name="given">What the client sent, if anything.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="problem">What is wrong. It names parameters of the tool and never repeats what was sent.</param>
    /// <returns>Whether the tool takes them.</returns>
    public static bool TryRead(IReadOnlyList<McpParameter> parameters, JsonElement? given, [NotNullWhen(true)] out McpArguments? arguments, [NotNullWhen(false)] out string? problem)
    {
        arguments = null;
        var read = new McpArguments();
        if (given is { } sent)
        {
            if (sent.ValueKind != JsonValueKind.Object)
            {
                problem = "The arguments must be an object.";
                return false;
            }

            foreach (var property in sent.EnumerateObject())
            {
                if (parameters.FirstOrDefault(p => p.Name == property.Name) is not { } parameter)
                {
                    problem = "Unknown argument. Allowed: " + (parameters.Count == 0 ? "none" : string.Join(", ", parameters.Select(static p => p.Name))) + ".";
                    return false;
                }

                if (parameter.Read(property.Value) is not { } value)
                {
                    problem = $"The argument \"{parameter.Name}\" does not match its schema.";
                    return false;
                }

                read._values[parameter.Name] = value;
            }
        }

        if (parameters.FirstOrDefault(p => p.IsRequired && !read._values.ContainsKey(p.Name)) is { } missing)
        {
            problem = $"The argument \"{missing.Name}\" is required.";
            return false;
        }

        problem = null;
        arguments = read;
        return true;
    }

    /// <summary>
    /// The value of an identifier, a day or a number.
    /// </summary>
    /// <typeparam name="T">The type the kind of the parameter is read as.</typeparam>
    /// <param name="name">The parameter.</param>
    /// <returns>The value, or <see langword="null"/> when it was left out.</returns>
    public T? Value<T>(string name)
        where T : struct
        => _values.TryGetValue(name, out var value) ? (T)value : null;

    /// <summary>
    /// The value of a text or a choice.
    /// </summary>
    /// <param name="name">The parameter.</param>
    /// <returns>The text, or <see langword="null"/> without one.</returns>
    public string? Text(string name) => _values.GetValueOrDefault(name) as string;
}
