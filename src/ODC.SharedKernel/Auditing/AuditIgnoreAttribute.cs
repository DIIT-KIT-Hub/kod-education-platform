namespace ODC.SharedKernel.Auditing;

/// <summary>
/// Keeps an entity or a property out of the audit trail's record of changes (the values before and after a save):
/// secrets, keys, hashes, technical state that says nothing to a reader.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class AuditIgnoreAttribute : Attribute;
