using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Auditing;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The record of what a save changes, for the audit entry of the action: every added, changed and removed entity with
/// its key and the entity before and after the save (added: only after; removed: only before; changed: both, with the
/// names of the properties whose value changed). Technical state is left out (<see cref="AuditIgnoreAttribute"/>, the
/// derived Identity fields and the tables of the infrastructure); secrets — the password's hash, the security stamp,
/// the sign-in's tokens and <see cref="AuditMaskAttribute"/> — show that they changed, never their values. Values the database generates in the save (an identity column) are not known yet and show as null.
/// </summary>
internal static class AuditChanges
{
    /// <summary>
    /// The longest value kept (a longer text is cut and marked).
    /// </summary>
    public const int MaxValueLength = 500;

    /// <summary>
    /// The longest record kept: a save that changes more is cut after the change that crosses it.
    /// </summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>
    /// The tables of the infrastructure and of the sign-in's secrets: never part of the record.
    /// </summary>
    private static readonly FrozenSet<Type> IgnoredTypes = FrozenSet.Create(
        typeof(AuditEntry),
        typeof(OutboxMessage),
        typeof(InboxMessage),
        typeof(IdentityUserLogin<Guid>),
        typeof(RefreshTokenFamily),
        typeof(DataProtectionKey),
        typeof(OutboxEmail),
        typeof(PlatformSecret));

    /// <summary>
    /// Properties of the Identity base types that are derived noise (they change with the properties they follow).
    /// </summary>
    private static readonly FrozenSet<string> IgnoredProperties = FrozenSet.Create(
        StringComparer.Ordinal,
        nameof(IdentityUser<>.ConcurrencyStamp),
        nameof(IdentityUser<>.NormalizedEmail),
        nameof(IdentityUser<>.NormalizedUserName),
        nameof(IdentityRole<>.NormalizedName));

    /// <summary>
    /// Secrets of Identity whose change is recorded without their value (<see cref="AuditMaskAttribute.Mask"/>): the
    /// password's hash and the security stamp of an account, and the value of a token of the sign-in (the
    /// authenticator's key, the recovery codes). A password set, changed or removed shows as a change of the hash.
    /// </summary>
    private static readonly FrozenSet<string> MaskedProperties = FrozenSet.Create(
        StringComparer.Ordinal,
        nameof(IdentityUser<>.PasswordHash),
        nameof(IdentityUser<>.SecurityStamp),
        nameof(IdentityUserToken<>.Value));

    /// <summary>
    /// Describes what the tracked changes of a context will write.
    /// </summary>
    /// <param name="tracker">The change tracker, before the save.</param>
    /// <returns>The changes worth recording, oldest first.</returns>
    public static List<AuditChange> Describe(ChangeTracker tracker)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        tracker.DetectChanges();
        var changes = new List<AuditChange>();
        foreach (var entry in tracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) || IsIgnored(entry.Metadata))
            {
                continue;
            }

            var change = Describe(entry);
            if (change is null)
            {
                continue;
            }

            changes.Add(change);
        }

        return changes;
    }

    /// <summary>
    /// Writes the record of an audit entry, cut after the change that crosses <see cref="MaxLength"/>.
    /// </summary>
    /// <param name="changes">The changes of the action's saves.</param>
    /// <returns>The record as JSON, or <see langword="null"/> when nothing changed.</returns>
    public static string? Write(IReadOnlyList<AuditChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
        {
            return null;
        }

        var kept = new List<AuditChange>();
        var length = 0;
        foreach (var change in changes)
        {
            kept.Add(change);
            length += JsonSerializer.Serialize(change, AuditChange.Json).Length;
            if (length > MaxLength)
            {
                kept.Add(new AuditChange("…", null, "Truncated", null, null, null));
                break;
            }
        }

        return JsonSerializer.Serialize(kept, AuditChange.Json);
    }

    /// <summary>
    /// Describes one entity's change.
    /// </summary>
    /// <param name="entry">The entity's entry.</param>
    /// <returns>The change, or <see langword="null"/> when no recorded property changed.</returns>
    private static AuditChange? Describe(EntityEntry entry)
    {
        var before = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var after = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var changed = new List<string>();
        foreach (var property in entry.Properties)
        {
            var metadata = property.Metadata;
            if (IsIgnored(metadata) || metadata.IsConcurrencyToken)
            {
                continue;
            }

            var masked = MaskedProperties.Contains(metadata.Name) || metadata.PropertyInfo?.GetCustomAttribute<AuditMaskAttribute>() is not null;
            if (entry.State != EntityState.Added)
            {
                before[metadata.Name] = Format(property.OriginalValue, masked);
            }

            if (entry.State != EntityState.Deleted)
            {
                // A value the database generates in the save (an identity column) is only a placeholder yet.
                after[metadata.Name] = property.IsTemporary ? null : Format(property.CurrentValue, masked);
            }

            if (entry.State == EntityState.Modified && property.IsModified && !ValuesEqual(property.OriginalValue, property.CurrentValue))
            {
                changed.Add(metadata.Name);
            }
        }

        if (entry.State == EntityState.Modified && changed.Count == 0)
        {
            return null;
        }

        return new AuditChange(
            EntityName(entry.Metadata),
            Key(entry),
            entry.State.ToString(),
            entry.State == EntityState.Added ? null : before,
            entry.State == EntityState.Deleted ? null : after,
            entry.State == EntityState.Modified ? changed : null);
    }

    /// <summary>
    /// Whether two values of a property are the same (lists and arrays by their items).
    /// </summary>
    /// <param name="original">The value before.</param>
    /// <param name="current">The value after.</param>
    /// <returns>True when nothing changed.</returns>
    private static bool ValuesEqual(object? original, object? current)
    {
        if (original is System.Collections.IEnumerable left and not string && current is System.Collections.IEnumerable right and not string)
        {
            return left.Cast<object?>().SequenceEqual(right.Cast<object?>());
        }

        return Equals(original, current);
    }

    /// <summary>
    /// The entity's name in the record: the class, or "Owner.Class" for an entity owned by another.
    /// </summary>
    /// <param name="type">The entity type.</param>
    /// <returns>The name.</returns>
    private static string EntityName(IEntityType type)
    {
        var owner = type.FindOwnership()?.PrincipalEntityType;
        return owner is null ? Plain(type.ClrType) : $"{Plain(owner.ClrType)}.{Plain(type.ClrType)}";

        // A generic type of Identity (IdentityUserToken`1) is named without its arity.
        static string Plain(Type clr) => clr.Name.Split('`')[0];
    }

    /// <summary>
    /// The entity's key values, joined by "/".
    /// </summary>
    /// <param name="entry">The entity's entry.</param>
    /// <returns>The key, or <see langword="null"/> for a keyless entity or one the database numbers in the save.</returns>
    private static string? Key(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null || key.Properties.Any(p => entry.Property(p.Name).IsTemporary))
        {
            return null;
        }

        return string.Join('/', key.Properties.Select(p => Convert.ToString(entry.Property(p.Name).CurrentValue ?? entry.Property(p.Name).OriginalValue, CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A value as the record shows it: invariant text, dates in ISO 8601, a binary value by its length, a long text cut.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="masked">Whether only the change may be shown.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Format(object? value, bool masked)
    {
        if (value is null)
        {
            return null;
        }

        if (masked)
        {
            return AuditMaskAttribute.Mask;
        }

        var text = value switch
        {
            byte[] bytes => string.Create(CultureInfo.InvariantCulture, $"<{bytes.Length} B>"),
            DateTimeOffset moment => moment.ToString("O", CultureInfo.InvariantCulture),
            DateTime moment => moment.ToString("O", CultureInfo.InvariantCulture),
            bool flag => flag ? "true" : "false",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            System.Collections.IEnumerable items and not string => string.Join(", ", items.Cast<object?>().Select(i => Format(i, masked: false))),
            _ => value.ToString(),
        };
        return text is { Length: > MaxValueLength } ? string.Concat(text.AsSpan(0, MaxValueLength), "…") : text;
    }

    /// <summary>
    /// Whether an entity type stays out of the record (the infrastructure's tables or <see cref="AuditIgnoreAttribute"/>).
    /// </summary>
    /// <param name="type">The entity type.</param>
    /// <returns>True to leave it out.</returns>
    private static bool IsIgnored(IEntityType type) =>
        IgnoredTypes.Contains(type.ClrType) || type.ClrType.GetCustomAttribute<AuditIgnoreAttribute>() is not null;

    /// <summary>
    /// Whether a property stays out of the record (a secret of Identity or <see cref="AuditIgnoreAttribute"/>).
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns>True to leave it out.</returns>
    private static bool IsIgnored(IProperty property) =>
        IgnoredProperties.Contains(property.Name) || property.PropertyInfo?.GetCustomAttribute<AuditIgnoreAttribute>() is not null;
}
