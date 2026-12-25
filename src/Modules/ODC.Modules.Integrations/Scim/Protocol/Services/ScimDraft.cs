using System.Text.Json;
using System.Text.RegularExpressions;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// A person as a request makes them: the attributes are set one by one by their paths (RFC 7644, §3.5.2), from a whole
/// resource and from the operations of a PATCH alike. The cabinet keeps one address and one phone: of the lists of a person it
/// takes the primary value, else the one for work. Attributes of the standard it does not keep (a title, an address, a
/// department) are passed over, as the standard allows: the identity systems send them all; an unknown one is refused.
/// </summary>
internal sealed partial class ScimDraft
{
    /// <summary>The longest phone number.</summary>
    private const int PhoneMaxLength = 32;

    /// <summary>The longest external identifier.</summary>
    private const int ExternalIdMaxLength = 256;

    /// <summary>The attributes of a user in the standard the cabinet does not keep.</summary>
    private static readonly HashSet<string> NotKept = new(StringComparer.OrdinalIgnoreCase)
    {
        "displayName", "nickName", "profileUrl", "title", "userType", "preferredLanguage", "locale", "timezone",
        "ims", "photos", "addresses", "entitlements", "roles", "x509Certificates", "password",
    };

    /// <summary>The attributes only the server sets.</summary>
    private static readonly HashSet<string> Fixed = new(StringComparer.OrdinalIgnoreCase) { "id", "meta", "groups", "schemas" };

    /// <summary>The address named by <c>userName</c>.</summary>
    private string? _userName;

    /// <summary>The address named by <c>emails</c>.</summary>
    private string? _email;

    /// <summary>The address the account has.</summary>
    private string? _current;

    /// <summary>The last name.</summary>
    private string? _lastName;

    /// <summary>The first name.</summary>
    private string? _firstName;

    /// <summary>The patronymic.</summary>
    private string? _middleName;

    /// <summary>The phone number.</summary>
    private string? _phone;

    /// <summary>The external identifier.</summary>
    private string? _externalId;

    /// <summary>Whether the person may sign in.</summary>
    private bool _active = true;

    /// <summary>
    /// Reads a whole resource.
    /// </summary>
    /// <param name="body">The resource.</param>
    /// <param name="current">The account it replaces, or <see langword="null"/> for a new one. A name or a phone left out goes;
    /// whether the person is active and their external identifier stay as they are, since leaving them out must neither
    /// unblock anybody nor lose the link.</param>
    /// <returns>The person.</returns>
    public static Result<ProvisionedProfileDto> Read(JsonElement body, ProvisionedProfileDto? current)
    {
        if (!Names(body, ScimNames.User))
        {
            return ScimErrors.Syntax();
        }

        var draft = new ScimDraft { _active = current?.IsActive ?? true, _externalId = current?.ExternalId };
        foreach (var attribute in body.EnumerateObject())
        {
            // What only the server sets is ignored in a whole resource, and so is what nobody knows (RFC 7644, §3.3 and §3.5.1).
            var known = !Fixed.Contains(attribute.Name) && attribute.Value.ValueKind != JsonValueKind.Null;
            if (known && draft.Set(attribute.Name, attribute.Value) is { } error && error.Code != ScimErrors.InvalidPath)
            {
                return error;
            }
        }

        return draft._userName is null ? ScimErrors.Value("userName") : draft.Finish();
    }

    /// <summary>
    /// Begins with an account as it is.
    /// </summary>
    /// <param name="current">The account.</param>
    /// <returns>The draft.</returns>
    public static ScimDraft Of(ProvisionedProfileDto current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return new ScimDraft
        {
            _current = current.Email,
            _lastName = current.LastName,
            _firstName = current.FirstName,
            _middleName = current.MiddleName,
            _phone = current.PhoneNumber,
            _externalId = current.ExternalId,
            _active = current.IsActive,
        };
    }

    /// <summary>
    /// Whether the <c>schemas</c> of a body name a schema.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="schema">The schema.</param>
    /// <returns>The result.</returns>
    public static bool Names(JsonElement body, string schema)
        => Find(body, "schemas") is { ValueKind: JsonValueKind.Array } schemas
            && schemas.EnumerateArray().Any(s => s.ValueKind == JsonValueKind.String && string.Equals(s.GetString(), schema, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds a member by its name, whatever the case (RFC 7643, §2.1).
    /// </summary>
    /// <param name="body">The object.</param>
    /// <param name="name">The name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public static JsonElement? Find(JsonElement body, string name)
    {
        foreach (var member in body.EnumerateObject())
        {
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return member.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Sets the attribute at a path, or removes it.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="value">The value; <see langword="null"/> or a JSON null removes the attribute.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public Error? Set(string path, JsonElement? value)
    {
        ArgumentNullException.ThrowIfNull(path);
        value = value is { ValueKind: JsonValueKind.Null } ? null : value;
        var text = path.StartsWith(ScimNames.User + ":", StringComparison.OrdinalIgnoreCase) ? path[(ScimNames.User.Length + 1)..] : path;
        if (text.StartsWith("urn:", StringComparison.OrdinalIgnoreCase))
        {
            // An extension (the enterprise one, or the organization's own): nothing of it is kept.
            return null;
        }

        var match = Path().Match(text);
        if (!match.Success)
        {
            return ScimErrors.Path();
        }

        var attribute = match.Groups["attribute"].Value;
        var filter = match.Groups["filter"] is { Success: true } inside ? inside.Value : null;
        var part = match.Groups["part"] is { Success: true } after ? after.Value : null;
        if (Fixed.Contains(attribute))
        {
            return ScimErrors.ReadOnly(attribute);
        }

        if (NotKept.Contains(attribute))
        {
            return null;
        }

        return attribute.ToUpperInvariant() switch
        {
            "NAME" when filter is null => SetName(part, value),
            "EMAILS" => SetEmail(filter, part, value),
            "PHONENUMBERS" => SetPhone(filter, part, value),
            "USERNAME" when filter is null && part is null => SetUserName(value),
            "EXTERNALID" when filter is null && part is null => SetText(value, "externalId", ExternalIdMaxLength, ref _externalId),
            "ACTIVE" when filter is null && part is null => SetActive(value),
            _ => ScimErrors.Path(),
        };
    }

    /// <summary>
    /// The person once every attribute is set.
    /// </summary>
    /// <returns>The person, or the refusal of what is missing.</returns>
    public Result<ProvisionedProfileDto> Finish()
    {
        if ((_userName ?? _email ?? _current) is not { } email)
        {
            return ScimErrors.Value("userName");
        }

        if (_lastName is null)
        {
            return ScimErrors.Value("name.familyName");
        }

        return _firstName is null
            ? ScimErrors.Value("name.givenName")
            : new ProvisionedProfileDto(email, _lastName, _firstName, _middleName, _phone, _externalId, _active);
    }

    /// <summary>
    /// The form of a path: an attribute, a condition on the values of a list, a part.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^(?<attribute>[A-Za-z][A-Za-z0-9_-]*)(?:\[(?<filter>[^\[\]]*)\])?(?:\.(?<part>[A-Za-z$][A-Za-z0-9_-]*))?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Path();

    /// <summary>
    /// The conditions on a list the identity systems use.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^\s*(?:type\s+eq\s+""(?<type>[A-Za-z]+)""|primary\s+eq\s+""?(?<primary>true|false)""?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Condition();

    /// <summary>
    /// Reads a text.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="maxLength">The longest text.</param>
    /// <returns>The text without spaces around it, or <see langword="null"/> when it is empty, too long or no text.</returns>
    private static string? ReadText(JsonElement? value, int maxLength)
        => value is { ValueKind: JsonValueKind.String } element && element.GetString()!.Trim() is { Length: > 0 } text && text.Length <= maxLength ? text : null;

    /// <summary>
    /// Sets a text that may be missing.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="maxLength">The longest text.</param>
    /// <param name="field">Where the text goes.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? SetText(JsonElement? value, string attribute, int maxLength, ref string? field)
    {
        var empty = value is null || (value is { ValueKind: JsonValueKind.String } text && string.IsNullOrWhiteSpace(text.GetString()));
        var read = ReadText(value, maxLength);
        if (!empty && read is null)
        {
            return ScimErrors.Value(attribute);
        }

        field = read;
        return null;
    }

    /// <summary>
    /// Sets a text that is always there.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="field">Where the text goes.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? SetRequired(JsonElement? value, string attribute, ref string? field)
    {
        if (value is null)
        {
            return ScimErrors.ReadOnly(attribute);
        }

        if (ReadText(value, User.NamePartMaxLength) is not { } text)
        {
            return ScimErrors.Value(attribute);
        }

        field = text;
        return null;
    }

    /// <summary>
    /// Reads an address in the cabinet's form.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="field">Where the address goes.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? SetAddress(JsonElement? value, string attribute, ref string? field)
    {
        var text = ReadText(value, User.EmailMaxLength);
        if (EmailAddress.Normalize(text) is not { Length: <= User.EmailMaxLength } address)
        {
            return text is null ? ScimErrors.Value(attribute) : Error.Validation(EmailAddress.Refusal(text), ScimErrors.InvalidValue);
        }

        field = address;
        return null;
    }

    /// <summary>
    /// Finds the value of a list the cabinet keeps.
    /// </summary>
    /// <param name="filter">The condition of the path, if any.</param>
    /// <param name="part">The part of the path, if any.</param>
    /// <param name="value">The value.</param>
    /// <param name="attribute">The attribute.</param>
    /// <returns>Whether the path means that value, the value itself (none when it is removed), and the refusal.</returns>
    private static (bool Meant, JsonElement? Value, Error? Error) Choose(string? filter, string? part, JsonElement? value, string attribute)
    {
        if (filter is not null)
        {
            var condition = Condition().Match(filter);
            if (!condition.Success)
            {
                return (false, null, ScimErrors.Path());
            }

            // Another address or phone of the person: the cabinet keeps the one for work.
            var meant = string.Equals(condition.Groups["type"].Value, "work", StringComparison.OrdinalIgnoreCase)
                || string.Equals(condition.Groups["primary"].Value, "true", StringComparison.OrdinalIgnoreCase);
            if (!meant)
            {
                return (false, null, null);
            }
        }

        if (part is not null && !string.Equals(part, "value", StringComparison.OrdinalIgnoreCase))
        {
            // The type, the display and the mark of the primary one are the cabinet's own.
            return part.ToUpperInvariant() is "TYPE" or "PRIMARY" or "DISPLAY" ? (false, null, null) : (false, null, ScimErrors.Path());
        }

        if (value is not { } given || (part is not null && given.ValueKind == JsonValueKind.String))
        {
            return (true, value, null);
        }

        return given.ValueKind switch
        {
            JsonValueKind.String when filter is not null => (true, given, null),
            JsonValueKind.Object => (true, Find(given, "value"), null),
            JsonValueKind.Array => (true, ChooseFrom(given), null),
            _ => (false, null, ScimErrors.Value(attribute)),
        };
    }

    /// <summary>
    /// The value of a list the cabinet keeps: the primary one, else the one for work, else the first.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The value, or <see langword="null"/> for an empty list.</returns>
    private static JsonElement? ChooseFrom(JsonElement list)
    {
        var items = list.EnumerateArray().Where(static i => i.ValueKind == JsonValueKind.Object).ToList();
        var chosen = items.Find(static i => Find(i, "primary") is { ValueKind: JsonValueKind.True });
        if (chosen.ValueKind == JsonValueKind.Undefined)
        {
            chosen = items.Find(static i => string.Equals(ReadText(Find(i, "type"), 32), "work", StringComparison.OrdinalIgnoreCase));
        }

        if (chosen.ValueKind == JsonValueKind.Undefined && items.Count > 0)
        {
            chosen = items[0];
        }

        return chosen.ValueKind == JsonValueKind.Undefined ? null : Find(chosen, "value");
    }

    /// <summary>
    /// Sets a part of the name, or all the parts an object holds.
    /// </summary>
    /// <param name="part">The part, or <see langword="null"/> for the whole name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? SetName(string? part, JsonElement? value)
    {
        switch (part?.ToUpperInvariant())
        {
            case "FAMILYNAME":
                return SetRequired(value, "name.familyName", ref _lastName);
            case "GIVENNAME":
                return SetRequired(value, "name.givenName", ref _firstName);
            case "MIDDLENAME":
                return SetText(value, "name.middleName", User.NamePartMaxLength, ref _middleName);
            case "FORMATTED" or "HONORIFICPREFIX" or "HONORIFICSUFFIX":
                return null;
            case not null:
                return ScimErrors.Path();
        }

        if (value is not { } name)
        {
            return ScimErrors.ReadOnly("name");
        }

        if (name.ValueKind != JsonValueKind.Object)
        {
            return ScimErrors.Value("name");
        }

        foreach (var member in name.EnumerateObject())
        {
            if (SetName(member.Name, member.Value.ValueKind == JsonValueKind.Null ? null : member.Value) is { } error && error.Code != ScimErrors.InvalidPath)
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>
    /// Sets the address the person signs in with.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? SetUserName(JsonElement? value)
        => value is null ? ScimErrors.ReadOnly("userName") : SetAddress(value, "userName", ref _userName);

    /// <summary>
    /// Sets the address by the list of addresses: <c>userName</c> decides when a request names both.
    /// </summary>
    /// <param name="filter">The condition of the path.</param>
    /// <param name="part">The part of the path.</param>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? SetEmail(string? filter, string? part, JsonElement? value)
    {
        var (meant, chosen, error) = Choose(filter, part, value, "emails");
        if (!meant)
        {
            return error;
        }

        return chosen is null ? ScimErrors.ReadOnly("emails") : SetAddress(chosen, "emails", ref _email);
    }

    /// <summary>
    /// Sets the phone number.
    /// </summary>
    /// <param name="filter">The condition of the path.</param>
    /// <param name="part">The part of the path.</param>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? SetPhone(string? filter, string? part, JsonElement? value)
    {
        var (meant, chosen, error) = Choose(filter, part, value, "phoneNumbers");
        return meant ? SetText(chosen, "phoneNumbers", PhoneMaxLength, ref _phone) : error;
    }

    /// <summary>
    /// Sets whether the person may sign in: a boolean, or its name as Entra ID sends it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Error? SetActive(JsonElement? value)
    {
        bool? active = value switch
        {
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            { ValueKind: JsonValueKind.String } text when bool.TryParse(text.GetString(), out var named) => named,
            _ => null,
        };
        if (active is not { } known)
        {
            return ScimErrors.Value("active");
        }

        _active = known;
        return null;
    }
}
