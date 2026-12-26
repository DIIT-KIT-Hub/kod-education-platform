using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Auditing;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The record of what a save changes, for the audit entry of the action: every added, changed and removed entity with
/// its key and the entity before and after the save (added: only after; removed: only before; changed: both, with the
/// names of the properties whose value changed). The values of complex properties (a stored file, a signer's
/// certificate) are recorded under their path ("Certificate.SerialNumber"). Technical state is left out
/// (<see cref="AuditIgnoreAttribute"/>, the derived Identity fields and the tables of the infrastructure); secrets — the
/// password's hash, the security stamp, the sign-in's tokens and <see cref="AuditMaskAttribute"/> (on a complex
/// property: every value inside it) — show that they changed, never their values; an entity with
/// <see cref="AuditBriefAttribute"/> shows only its identifiers and the names of what changed. Values the database
/// generates in the save (an identity column) are not known yet and show as null. What an entity type records is read
/// from its metadata once and kept.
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
        typeof(AuditLink),
        typeof(AuditCheckpoint),
        typeof(QuarantinedAuditLink),
        typeof(OutboxMessage),
        typeof(InboxMessage),
        typeof(IdentityUserLogin<Guid>),
        typeof(RefreshTokenFamily),
        typeof(TwoFactorRedemption),
        typeof(SignInGuard),
        typeof(DataProtectionKey),
        typeof(OutboxEmail),
        typeof(MemberRepair),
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
    /// What each entity type records, read from its metadata on first use (a model lives as long as its context type,
    /// so the table never holds a model that is gone).
    /// </summary>
    private static readonly ConditionalWeakTable<IEntityType, Shape> Shapes = [];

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
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var shape = ShapeOf(entry.Metadata);
            if (shape.Ignored || Describe(entry, shape) is not { } change)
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
                kept.Add(new AuditChange("…", null, AuditChangeState.Truncated, null, null, null));
                break;
            }
        }

        return JsonSerializer.Serialize(kept, AuditChange.Json);
    }

    /// <summary>
    /// What an entity type records (cached).
    /// </summary>
    /// <param name="type">The entity type.</param>
    /// <returns>Its shape.</returns>
    internal static Shape ShapeOf(IEntityType type) => Shapes.GetValue(type, Read);

    /// <summary>
    /// Describes one entity's change.
    /// </summary>
    /// <param name="entry">The entity's entry.</param>
    /// <param name="shape">What its type records.</param>
    /// <returns>The change, or <see langword="null"/> when no recorded property changed.</returns>
    private static AuditChange? Describe(EntityEntry entry, Shape shape)
    {
        var before = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var after = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var changed = new List<string>();
        foreach (var field in shape.Fields)
        {
            var property = field.EntryOf(entry);
            if (field.Shown && entry.State != EntityState.Added)
            {
                before[field.Name] = Format(property.OriginalValue, field.Masked);
            }

            if (field.Shown && entry.State != EntityState.Deleted)
            {
                // A value the database generates in the save (an identity column) is only a placeholder yet.
                after[field.Name] = property.IsTemporary ? null : Format(property.CurrentValue, field.Masked);
            }

            if (entry.State == EntityState.Modified && property.IsModified && !ValuesEqual(property.OriginalValue, property.CurrentValue))
            {
                changed.Add(field.Name);
            }
        }

        if (entry.State == EntityState.Modified && changed.Count == 0)
        {
            return null;
        }

        return new AuditChange(
            shape.Name,
            Key(entry, shape),
            StateOf(entry.State),
            entry.State == EntityState.Added ? null : before,
            entry.State == EntityState.Deleted ? null : after,
            entry.State == EntityState.Modified ? changed : null);
    }

    /// <summary>
    /// The recorded state of an entity's change.
    /// </summary>
    /// <param name="state">The state in the change tracker.</param>
    /// <returns>The state in the record.</returns>
    private static AuditChangeState StateOf(EntityState state) => state switch
    {
        EntityState.Added => AuditChangeState.Added,
        EntityState.Modified => AuditChangeState.Modified,
        EntityState.Deleted => AuditChangeState.Deleted,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Only an added, changed or removed entity is recorded."),
    };

    /// <summary>
    /// Reads what an entity type records from its metadata.
    /// </summary>
    /// <param name="type">The entity type.</param>
    /// <returns>Its shape.</returns>
    private static Shape Read(IEntityType type)
    {
        var ignored = IgnoredTypes.Contains(type.ClrType) || type.ClrType.GetCustomAttribute<AuditIgnoreAttribute>() is not null;
        var brief = type.ClrType.GetCustomAttribute<AuditBriefAttribute>() is not null;
        var fields = new List<Field>();
        if (!ignored)
        {
            AddFields(fields, type, [], prefix: string.Empty, masked: false, brief);
        }

        return new Shape(EntityName(type), ignored, [.. fields], type.FindPrimaryKey()?.Properties.ToArray() ?? []);
    }

    /// <summary>
    /// Adds the recorded properties of a type (the entity or a complex type inside it) and of its complex properties.
    /// </summary>
    /// <param name="fields">The fields found so far.</param>
    /// <param name="type">The entity or complex type.</param>
    /// <param name="route">The complex properties that lead from the entity to the type.</param>
    /// <param name="prefix">The path of the type in the record ("" for the entity, "Certificate." inside one).</param>
    /// <param name="masked">Whether a complex property on the way is masked.</param>
    /// <param name="brief">Whether the entity records only its identifiers.</param>
    private static void AddFields(List<Field> fields, ITypeBase type, IComplexProperty[] route, string prefix, bool masked, bool brief)
    {
        foreach (var property in type.GetProperties())
        {
            if (IsIgnored(property) || property.IsConcurrencyToken)
            {
                continue;
            }

            var secret = masked || MaskedProperties.Contains(property.Name) || property.PropertyInfo?.GetCustomAttribute<AuditMaskAttribute>() is not null;
            var shown = !brief || (route.Length == 0 && (property.IsKey() || property.IsForeignKey()));
            fields.Add(new Field(prefix + property.Name, route, property, secret, shown));
        }

        foreach (var complex in type.GetComplexProperties())
        {
            // A collection of complex values has no entry of its own per item: none is mapped yet.
            if (complex.IsCollection || complex.PropertyInfo?.GetCustomAttribute<AuditIgnoreAttribute>() is not null)
            {
                continue;
            }

            var secret = masked || complex.PropertyInfo?.GetCustomAttribute<AuditMaskAttribute>() is not null;
            AddFields(fields, complex.ComplexType, [.. route, complex], $"{prefix}{complex.Name}.", secret, brief);
        }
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
    /// <param name="shape">What its type records.</param>
    /// <returns>The key, or <see langword="null"/> for a keyless entity or one the database numbers in the save.</returns>
    private static string? Key(EntityEntry entry, Shape shape)
    {
        if (shape.Key.Length == 0)
        {
            return null;
        }

        var parts = new string?[shape.Key.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var property = entry.Property(shape.Key[i]);
            if (property.IsTemporary)
            {
                return null;
            }

            parts[i] = Convert.ToString(property.CurrentValue ?? property.OriginalValue, CultureInfo.InvariantCulture);
        }

        return string.Join('/', parts);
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
    /// Whether a property stays out of the record (derived Identity noise or <see cref="AuditIgnoreAttribute"/>).
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns>True to leave it out.</returns>
    private static bool IsIgnored(IProperty property) =>
        IgnoredProperties.Contains(property.Name) || property.PropertyInfo?.GetCustomAttribute<AuditIgnoreAttribute>() is not null;

    /// <summary>
    /// What an entity type records.
    /// </summary>
    /// <param name="Name">The entity's name in the record.</param>
    /// <param name="Ignored">Whether the entity stays out of the record.</param>
    /// <param name="Fields">The properties recorded, those of its complex properties included.</param>
    /// <param name="Key">The properties of its primary key.</param>
    internal sealed record Shape(string Name, bool Ignored, Field[] Fields, IProperty[] Key);

    /// <summary>
    /// A recorded property.
    /// </summary>
    /// <param name="Name">Its path in the record ("Title", "Certificate.SerialNumber").</param>
    /// <param name="Route">The complex properties that lead from the entity to it (none for the entity's own).</param>
    /// <param name="Property">The property.</param>
    /// <param name="Masked">Whether only its change is shown.</param>
    /// <param name="Shown">Whether its values are shown at all (a brief record shows only identifiers).</param>
    internal sealed record Field(string Name, IComplexProperty[] Route, IProperty Property, bool Masked, bool Shown)
    {
        /// <summary>
        /// The property's entry of an entity's entry.
        /// </summary>
        /// <param name="entry">The entity's entry.</param>
        /// <returns>The property's entry.</returns>
        public PropertyEntry EntryOf(EntityEntry entry)
        {
            if (Route.Length == 0)
            {
                return entry.Property(Property);
            }

            var complex = entry.ComplexProperty(Route[0]);
            for (var i = 1; i < Route.Length; i++)
            {
                complex = complex.ComplexProperty(Route[i]);
            }

            return complex.Property(Property);
        }
    }
}
