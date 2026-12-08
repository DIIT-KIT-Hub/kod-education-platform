namespace ODC.SharedKernel.Auditing;

/// <summary>
/// Gives an entity a brief record in the audit trail's record of changes: that it was added, changed or removed, its
/// key, its identifiers (the key and the foreign keys) with their values and the names of the properties that changed,
/// but no other value. For content written in great numbers whose values say nothing to an auditor and only grow the
/// trail (chat messages, their files and reactions, reactions to news, views).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class AuditBriefAttribute : Attribute;
