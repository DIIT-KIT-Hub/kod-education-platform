namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The names of the protocol (RFC 7643 and 7644).
/// </summary>
internal static class ScimNames
{
    /// <summary>The media type of every body.</summary>
    public const string MediaType = "application/scim+json";

    /// <summary>The schema of a user.</summary>
    public const string User = "urn:ietf:params:scim:schemas:core:2.0:User";

    /// <summary>The schema of the configuration of the service.</summary>
    public const string ProviderConfig = "urn:ietf:params:scim:schemas:core:2.0:ServiceProviderConfig";

    /// <summary>The schema of a kind of resource.</summary>
    public const string ResourceType = "urn:ietf:params:scim:schemas:core:2.0:ResourceType";

    /// <summary>The schema of a schema.</summary>
    public const string Schema = "urn:ietf:params:scim:schemas:core:2.0:Schema";

    /// <summary>The message of a list.</summary>
    public const string ListResponse = "urn:ietf:params:scim:api:messages:2.0:ListResponse";

    /// <summary>The message of a PATCH.</summary>
    public const string PatchOperation = "urn:ietf:params:scim:api:messages:2.0:PatchOp";

    /// <summary>The message of a refusal.</summary>
    public const string Error = "urn:ietf:params:scim:api:messages:2.0:Error";
}
