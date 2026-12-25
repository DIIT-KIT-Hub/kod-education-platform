namespace ODC.Platform.Security;

/// <summary>
/// Marks an address of the signing without an account: its request is authenticated by the cookie of an invitation alone
/// (<see cref="ExternalSignerDefaults"/>); the sign-in of the same browser is neither read nor renewed.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ExternalSignerAttribute : Attribute;
