namespace ODC.Modules.People.Contracts.Dtos;

/// <summary>
/// The codes of the refusals of <see cref="Services.IAccountProvisioning"/> the caller tells apart.
/// </summary>
public static class ProvisioningCodes
{
    /// <summary>
    /// The address or the external identifier cannot be used. One answer for every reason: an address of another
    /// organization's person is told apart from no other conflict (audit finding TEN-05).
    /// </summary>
    public const string Uniqueness = "uniqueness";

    /// <summary>The account is changed by administrators alone: it holds more, or works in another organization too.</summary>
    public const string Protected = "account_protected";

    /// <summary>The account changed since the version the caller named.</summary>
    public const string VersionMismatch = "version_mismatch";

    /// <summary>The unit or the role of the connection is gone, or the role may not be given by a connection.</summary>
    public const string Target = "provisioning_target";
}
