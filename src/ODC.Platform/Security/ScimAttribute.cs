namespace ODC.Platform.Security;

/// <summary>
/// Marks an address of SCIM: its request is authenticated by the token of a provisioning connection alone
/// (<see cref="ScimDefaults"/>); the cookies of a browser are neither read nor renewed there, and the token opens no other
/// address.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ScimAttribute : Attribute;
