using System.Text.Json;
using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The operations of a PATCH (RFC 7644, §3.5.2): with a path, as Entra ID sends them, and without one, as Okta does. All of
/// them are applied or none.
/// </summary>
internal static class ScimPatch
{
    /// <summary>
    /// The most operations of one request.
    /// </summary>
    public const int MaxOperations = 100;

    /// <summary>
    /// Applies the operations to an account.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="current">The account.</param>
    /// <returns>The person as they should be.</returns>
    public static Result<ProvisionedProfileDto> Apply(JsonElement body, ProvisionedProfileDto current)
    {
        if (!ScimDraft.Names(body, ScimNames.PatchOperation)
            || ScimDraft.Find(body, "Operations") is not { ValueKind: JsonValueKind.Array } operations
            || operations.GetArrayLength() is 0 or > MaxOperations)
        {
            return ScimErrors.Syntax();
        }

        var draft = ScimDraft.Of(current);
        foreach (var operation in operations.EnumerateArray())
        {
            if (Apply(draft, operation) is { } error)
            {
                return error;
            }
        }

        return draft.Finish();
    }

    /// <summary>
    /// Applies one operation.
    /// </summary>
    /// <param name="draft">The person.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? Apply(ScimDraft draft, JsonElement operation)
    {
        if (operation.ValueKind != JsonValueKind.Object || ScimDraft.Find(operation, "op") is not { ValueKind: JsonValueKind.String } named)
        {
            return ScimErrors.Syntax();
        }

        var path = ScimDraft.Find(operation, "path");
        if (path is { ValueKind: not (JsonValueKind.String or JsonValueKind.Null) })
        {
            return ScimErrors.Path();
        }

        var target = path is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
        var value = ScimDraft.Find(operation, "value");
        return named.GetString()!.ToUpperInvariant() switch
        {
            "REMOVE" => string.IsNullOrEmpty(target)
                ? Error.Validation(Texts.T("Операція вилучення має називати атрибут."), ScimErrors.NoTarget)
                : draft.Set(target, null),
            "ADD" or "REPLACE" => SetAt(draft, target, value),
            _ => ScimErrors.Syntax(),
        };
    }

    /// <summary>
    /// Sets the attribute at a path, or without one every attribute the value holds: the name of each is a path of its own.
    /// </summary>
    /// <param name="draft">The person.</param>
    /// <param name="path">The path, if any.</param>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? SetAt(ScimDraft draft, string? path, JsonElement? value)
    {
        if (value is not { } given)
        {
            return ScimErrors.Value("value");
        }

        if (!string.IsNullOrEmpty(path))
        {
            return draft.Set(path, given);
        }

        if (given.ValueKind != JsonValueKind.Object)
        {
            return ScimErrors.Value("value");
        }

        foreach (var attribute in given.EnumerateObject())
        {
            // Okta repeats the identifier and the schemas of the person in the value: they change nothing.
            var repeated = attribute.Name.ToUpperInvariant() is "ID" or "SCHEMAS" or "META";
            if (!repeated && draft.Set(attribute.Name, attribute.Value) is { } error)
            {
                return error;
            }
        }

        return null;
    }
}
