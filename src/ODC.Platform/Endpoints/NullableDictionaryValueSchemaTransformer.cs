using System.Reflection;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Keeps the nullability of a dictionary's values in the OpenAPI document: a property of type
/// <c>IReadOnlyDictionary&lt;string, string?&gt;</c> holds JSON nulls, but the generator documents its values as plain
/// strings (it reads no nullability of generic arguments), so the client's types would say a value is never null.
/// </summary>
public sealed class NullableDictionaryValueSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);
        if (schema.AdditionalProperties is OpenApiSchema values
            && values.Type is { } type
            && context.JsonPropertyInfo?.AttributeProvider is PropertyInfo property
            && HasNullableValues(property))
        {
            values.Type = type | JsonSchemaType.Null;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Whether a property is a dictionary whose values are declared nullable.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns>True for <c>IDictionary&lt;K, V?&gt;</c>, <c>IReadOnlyDictionary&lt;K, V?&gt;</c> and their kin.</returns>
    private static bool HasNullableValues(PropertyInfo property)
    {
        // A context is not thread-safe: one per call.
        var info = new NullabilityInfoContext().Create(property);
        return info.GenericTypeArguments is [_, { ReadState: NullabilityState.Nullable }];
    }
}
