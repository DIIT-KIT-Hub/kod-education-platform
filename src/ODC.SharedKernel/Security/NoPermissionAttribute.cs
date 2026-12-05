namespace ODC.SharedKernel.Security;

/// <summary>
/// Marks a request that needs no permission on purpose: a step of the sign-in, or something every signed-in person does
/// with their own data (their profile, notifications, requests to the support), where the handler's data rules decide.
/// Every other request names its permission with <see cref="RequirePermissionAttribute"/> (checked by the architecture
/// tests), so a request is never left open by mistake.
/// </summary>
/// <param name="reason">Why no permission is needed.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class NoPermissionAttribute(string reason) : Attribute
{
    /// <summary>
    /// Gets why no permission is needed.
    /// </summary>
    public string Reason { get; } = reason;
}
