using ODC.Platform.Shared.Domain.Audit;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The marker of the double audit (<see cref="AuditEntry.CopyFor"/>): only the platform's copy of an organization's entry
/// begins with the organization's code in brackets, so details a user typed cannot pass for one.
/// </summary>
public sealed class AuditEntryTests
{
    [Fact]
    public void Details_cannot_begin_like_the_copy_of_an_organizations_entry()
    {
        var entry = new AuditEntry(DateTimeOffset.UtcNow, "role.created", null, "Адмін", null, null, "[ORG] Роль «X»", null);

        Assert.Equal("［ORG] Роль «X»", entry.Details);
        Assert.Equal("Роль «[X]»", new AuditEntry(DateTimeOffset.UtcNow, "role.created", null, null, null, null, "Роль «[X]»", null).Details);
    }

    [Fact]
    public void The_copy_names_the_organization_and_keeps_the_record()
    {
        var entry = new AuditEntry(DateTimeOffset.UtcNow, "document.created", Guid.NewGuid(), "Адмін", "Document", "1", "[Чернетка] Наказ", "10.0.0.1");
        entry.RecordChanges("[]");

        var copy = entry.CopyFor("ORG");

        Assert.Equal("[ORG] ［Чернетка] Наказ", copy.Details);
        Assert.Equal("[]", copy.Changes);
        Assert.Equal((entry.OccurredAt, entry.Action, entry.UserId, entry.EntityId, entry.IpAddress), (copy.OccurredAt, copy.Action, copy.UserId, copy.EntityId, copy.IpAddress));
        var full = new AuditEntry(DateTimeOffset.UtcNow, "document.created", null, null, null, null, new string('x', 2000), null);
        Assert.Equal(2000, full.CopyFor("ORG").Details!.Length);
    }
}
