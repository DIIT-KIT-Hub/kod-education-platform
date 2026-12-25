using System.Globalization;
using System.Text.Json.Nodes;
using ODC.Modules.People.Contracts.Dtos;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The resources of the protocol: people and lists. What the cabinet does not keep, and what is none of the identity system's
/// business (a taxpayer number, other positions, permissions), is not in them.
/// </summary>
internal static class ScimResources
{
    /// <summary>
    /// The address of the people under the base address.
    /// </summary>
    public const string Users = "/Users";

    /// <summary>
    /// Describes a person.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="baseUrl">The base address.</param>
    /// <returns>The resource.</returns>
    public static JsonObject User(ProvisionedAccountDto account, string baseUrl)
    {
        ArgumentNullException.ThrowIfNull(account);
        var profile = account.Profile;
        var formatted = string.Join(' ', new[] { profile.LastName, profile.FirstName, profile.MiddleName }.Where(static p => !string.IsNullOrEmpty(p)));
        var name = new JsonObject { ["formatted"] = formatted, ["familyName"] = profile.LastName, ["givenName"] = profile.FirstName };
        if (profile.MiddleName is { } middleName)
        {
            name["middleName"] = middleName;
        }

        var resource = new JsonObject { ["schemas"] = new JsonArray(ScimNames.User), ["id"] = account.Id.ToString() };
        if (profile.ExternalId is { } externalId)
        {
            resource["externalId"] = externalId;
        }

        resource["userName"] = profile.Email;
        resource["name"] = name;
        resource["displayName"] = formatted;
        resource["active"] = profile.IsActive;
        resource["emails"] = new JsonArray(new JsonObject { ["value"] = profile.Email, ["type"] = "work", ["primary"] = true });
        if (profile.PhoneNumber is { } phone)
        {
            resource["phoneNumbers"] = new JsonArray(new JsonObject { ["value"] = phone, ["type"] = "work" });
        }

        resource["meta"] = new JsonObject
        {
            ["resourceType"] = "User",
            ["created"] = Moment(account.CreatedAt),
            ["lastModified"] = Moment(account.UpdatedAt),
            ["location"] = LocationOf(account.Id, baseUrl),
            ["version"] = ScimVersions.Tag(account.Version),
        };
        return resource;
    }

    /// <summary>
    /// The address of a person.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="baseUrl">The base address.</param>
    /// <returns>The address.</returns>
    public static string LocationOf(Guid id, string baseUrl) => $"{baseUrl}{Users}/{id}";

    /// <summary>
    /// Builds a list.
    /// </summary>
    /// <param name="items">The resources of the page.</param>
    /// <param name="total">How many there are in all.</param>
    /// <param name="startIndex">The place of the first one, from 1.</param>
    /// <returns>The message.</returns>
    public static JsonObject List(IEnumerable<JsonObject> items, int total, int startIndex)
    {
        var resources = new JsonArray([.. items]);
        return new JsonObject
        {
            ["schemas"] = new JsonArray(ScimNames.ListResponse),
            ["totalResults"] = total,
            ["startIndex"] = startIndex,
            ["itemsPerPage"] = resources.Count,
            ["Resources"] = resources,
        };
    }

    /// <summary>
    /// Writes a moment as the protocol does.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text in UTC.</returns>
    private static string Moment(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
