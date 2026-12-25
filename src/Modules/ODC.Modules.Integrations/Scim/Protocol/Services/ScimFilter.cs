using System.Text.Json;
using System.Text.RegularExpressions;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The filters of the list: one equality of the sign-in name, the address or the external identifier, which is what an identity
/// system asks to find a person. Anything else is refused, never answered with a wider list.
/// </summary>
internal static partial class ScimFilter
{
    /// <summary>
    /// The longest filter.
    /// </summary>
    private const int MaxLength = 1024;

    /// <summary>
    /// Reads a filter.
    /// </summary>
    /// <param name="filter">The text, or <see langword="null"/> for everybody.</param>
    /// <returns>The filter, or the refusal.</returns>
    public static Result<ProvisionedFilterDto> Read(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return new ProvisionedFilterDto(null, null);
        }

        var match = filter.Length <= MaxLength ? Equality().Match(filter) : null;
        if (match is not { Success: true } || Unquote(match.Groups["value"].Value) is not { } value)
        {
            return Error.Validation(Texts.T("Кабінет приймає лише фільтри userName eq, externalId eq та emails.value eq."), ScimErrors.InvalidFilter);
        }

        // A text that is no address belongs to nobody: Entra ID asks for one to test the connection.
        return string.Equals(match.Groups["attribute"].Value, "externalId", StringComparison.OrdinalIgnoreCase)
            ? new ProvisionedFilterDto(null, value)
            : new ProvisionedFilterDto(EmailAddress.Normalize(value) ?? value, null);
    }

    /// <summary>
    /// The one form of a filter.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^\s*(?:urn:ietf:params:scim:schemas:core:2\.0:User:)?(?<attribute>userName|externalId|emails\.value)\s+eq\s+(?<value>""(?:[^""\\]|\\.)*"")\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Equality();

    /// <summary>
    /// Reads a text of a filter, written like one of JSON.
    /// </summary>
    /// <param name="text">The text with its quotes.</param>
    /// <returns>The value, or <see langword="null"/> when it cannot be read.</returns>
    private static string? Unquote(string text)
    {
        try
        {
            var value = JsonElement.Parse(text).GetString();
            return value?.Contains('\0', StringComparison.Ordinal) == false ? value : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
