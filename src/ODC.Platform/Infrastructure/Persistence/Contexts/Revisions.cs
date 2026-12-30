using System.Buffers.Text;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// The revisions the forms of the cabinet name: the answer a form is filled from tells the revision of what it shows, the
/// change carries it back, and one that is not the current any more is refused with
/// <see cref="ODC.SharedKernel.Results.Error.Concurrency"/>, so a form left open never writes a former state back over somebody
/// else's change. For the client a revision is a text without a meaning.
/// </summary>
public static class Revisions
{
    /// <summary>
    /// The shadow property that holds the version PostgreSQL gives a row (<c>xmin</c>) in the entities that have one.
    /// </summary>
    public const string Version = "Version";

    /// <summary>
    /// The revision of a row by its version. A query names the version itself:
    /// <c>EF.Property&lt;uint&gt;(entity, Revisions.Version)</c>, since an entity read without tracking does not keep it.
    /// </summary>
    /// <param name="version">The version of the row.</param>
    /// <returns>The revision.</returns>
    public static string Of(uint version) => version.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The revision of an entity the context tracks, as the entity was read.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="entity">The tracked entity.</param>
    /// <returns>The revision.</returns>
    public static string Of(DbContext db, object entity)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(entity);
        return Of((uint)db.Entry(entity).Property(Version).OriginalValue!);
    }

    /// <summary>
    /// The revision of what a form holds, for data whose rows change without the form's part of them (the attempts to sign in
    /// of an account, the failures of a webhook) or lie in several tables. Only what the reader is shown belongs into it:
    /// whether a revision fits would tell the rest.
    /// </summary>
    /// <typeparam name="T">The type of the content.</typeparam>
    /// <param name="content">The content, with its lists in an order of their own.</param>
    /// <returns>The revision.</returns>
    public static string OfContent<T>(T content) => Base64Url.EncodeToString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));

    /// <summary>
    /// Whether a change was made from another state than the one that stands.
    /// </summary>
    /// <param name="named">The revision the change names; <see langword="null"/> for a change made from no form.</param>
    /// <param name="current">The revision that stands.</param>
    /// <returns><see langword="true"/> when the change is to be refused.</returns>
    public static bool IsStale(string? named, string current) => named is not null && !string.Equals(named, current, StringComparison.Ordinal);

    /// <summary>
    /// Counts a change of an entity's parts, which are rows of their own, as a change of the entity: its row gets a new
    /// version, and of two changes at once the second one is refused.
    /// </summary>
    /// <typeparam name="TEntity">The type of the entity.</typeparam>
    /// <typeparam name="TPart">The type of its parts.</typeparam>
    /// <param name="db">The database context.</param>
    /// <param name="entity">The tracked entity, already changed.</param>
    /// <param name="property">A property of the entity, written again as it is.</param>
    public static void CountParts<TEntity, TPart>(DbContext db, TEntity entity, Expression<Func<TEntity, string>> property)
        where TEntity : class
        where TPart : class
    {
        ArgumentNullException.ThrowIfNull(db);
        if (db.ChangeTracker.Entries<TPart>().Any(static part => part.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            && db.Entry(entity) is { State: EntityState.Unchanged or EntityState.Modified } entry)
        {
            entry.Property(property).IsModified = true;
        }
    }
}
