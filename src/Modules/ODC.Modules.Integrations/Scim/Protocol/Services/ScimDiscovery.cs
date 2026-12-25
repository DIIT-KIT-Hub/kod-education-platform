using System.Text.Json.Nodes;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// What the service tells of itself (RFC 7643, §5 to §7): only what it really does. What it does not support it says so.
/// </summary>
internal static class ScimDiscovery
{
    /// <summary>
    /// The largest page of people.
    /// </summary>
    public const int MaxResults = 200;

    /// <summary>
    /// The configuration of the service.
    /// </summary>
    /// <param name="baseUrl">The base address.</param>
    /// <returns>The resource.</returns>
    public static JsonObject ProviderConfig(string baseUrl) => new()
    {
        ["schemas"] = new JsonArray(ScimNames.ProviderConfig),
        ["patch"] = new JsonObject { ["supported"] = true },
        ["bulk"] = new JsonObject { ["supported"] = false, ["maxOperations"] = 0, ["maxPayloadSize"] = 0 },
        ["filter"] = new JsonObject { ["supported"] = true, ["maxResults"] = MaxResults },
        ["changePassword"] = new JsonObject { ["supported"] = false },
        ["sort"] = new JsonObject { ["supported"] = false },
        ["etag"] = new JsonObject { ["supported"] = true },
        ["authenticationSchemes"] = new JsonArray(new JsonObject
        {
            ["type"] = "oauthbearertoken",
            ["name"] = "Bearer token",
            ["description"] = "The token of a provisioning connection created in the cabinet.",
            ["primary"] = true,
        }),
        ["meta"] = new JsonObject { ["resourceType"] = "ServiceProviderConfig", ["location"] = $"{baseUrl}/ServiceProviderConfig" },
    };

    /// <summary>
    /// The one kind of resource.
    /// </summary>
    /// <param name="baseUrl">The base address.</param>
    /// <returns>The resource.</returns>
    public static JsonObject UserType(string baseUrl) => new()
    {
        ["schemas"] = new JsonArray(ScimNames.ResourceType),
        ["id"] = "User",
        ["name"] = "User",
        ["endpoint"] = ScimResources.Users,
        ["description"] = "User account",
        ["schema"] = ScimNames.User,
        ["meta"] = new JsonObject { ["resourceType"] = "ResourceType", ["location"] = $"{baseUrl}/ResourceTypes/User" },
    };

    /// <summary>
    /// The schema of a user: the attributes the cabinet keeps, and no other.
    /// </summary>
    /// <param name="baseUrl">The base address.</param>
    /// <returns>The resource.</returns>
    public static JsonObject UserSchema(string baseUrl) => new()
    {
        ["schemas"] = new JsonArray(ScimNames.Schema),
        ["id"] = ScimNames.User,
        ["name"] = "User",
        ["description"] = "User account",
        ["attributes"] = new JsonArray(
            Attribute("userName", "The e-mail address the person signs in with.", required: true, uniqueness: "server"),
            Complex(
                "name",
                "The name of the person.",
                many: false,
                Attribute("formatted", "The full name.", readOnly: true),
                Attribute("familyName", "The last name.", required: true),
                Attribute("givenName", "The first name.", required: true),
                Attribute("middleName", "The patronymic.")),
            Attribute("displayName", "The full name.", readOnly: true),
            Attribute("active", "Whether the person may sign in.", type: "boolean"),
            Complex(
                "emails",
                "The same address as userName; userName decides when both are sent.",
                many: true,
                Attribute("value", "The address."),
                Attribute("type", "Always work.", readOnly: true),
                Attribute("primary", "Always true.", type: "boolean", readOnly: true)),
            Complex(
                "phoneNumbers",
                "The one phone number: the primary, else the one for work.",
                many: true,
                Attribute("value", "The number."),
                Attribute("type", "Always work.", readOnly: true))),
        ["meta"] = new JsonObject { ["resourceType"] = "Schema", ["location"] = $"{baseUrl}/Schemas/{ScimNames.User}" },
    };

    /// <summary>
    /// Describes a simple attribute.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What it is.</param>
    /// <param name="type">Its type.</param>
    /// <param name="required">Whether it is always there.</param>
    /// <param name="readOnly">Whether only the server sets it.</param>
    /// <param name="uniqueness">Where it is unique.</param>
    /// <returns>The description.</returns>
    private static JsonObject Attribute(string name, string description, string type = "string", bool required = false, bool readOnly = false, string uniqueness = "none")
    {
        var attribute = new JsonObject
        {
            ["name"] = name,
            ["type"] = type,
            ["multiValued"] = false,
            ["description"] = description,
            ["required"] = required,
            ["mutability"] = readOnly ? "readOnly" : "readWrite",
            ["returned"] = "default",
        };
        if (type == "string")
        {
            attribute["caseExact"] = false;
            attribute["uniqueness"] = uniqueness;
        }

        return attribute;
    }

    /// <summary>
    /// Describes an attribute with parts.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What it is.</param>
    /// <param name="many">Whether it is a list.</param>
    /// <param name="parts">Its parts.</param>
    /// <returns>The description.</returns>
    private static JsonObject Complex(string name, string description, bool many, params JsonNode[] parts) => new()
    {
        ["name"] = name,
        ["type"] = "complex",
        ["multiValued"] = many,
        ["description"] = description,
        ["required"] = !many,
        ["mutability"] = "readWrite",
        ["returned"] = "default",
        ["subAttributes"] = new JsonArray(parts),
    };
}
