namespace ODC.SharedKernel.Auditing;

/// <summary>
/// Records that a property changed without its values: the audit trail shows a mask before and after, so a reader sees
/// the change but not the value (a phone number, an e-mail sent to a person, a secret's version). On a complex property
/// (a stored file) it masks every value inside it.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class AuditMaskAttribute : Attribute
{
    /// <summary>
    /// What the audit trail shows instead of a masked value.
    /// </summary>
    public const string Mask = "***";
}
