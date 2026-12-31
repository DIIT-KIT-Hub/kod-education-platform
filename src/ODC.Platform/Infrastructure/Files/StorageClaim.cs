using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The mark of the cabinet that works with an object storage: the object <see cref="MarkerObject"/> names the installation
/// and the moment a running process renewed it last (<see cref="StorageClaimService"/>). A restore replaces files, and an
/// empty database says nothing of the bucket its settings name: a trial restore on another machine with the settings of
/// production would replace the files of the cabinet at work (review R5-E01). The sweeps ask it too: a cabinet whose database
/// knows nothing of the files here must delete none of them (review R5-F01). A folder belongs to its machine and has no mark.
/// </summary>
/// <param name="stores">Where the files are.</param>
/// <param name="master">The master database, a part of the installation's identity.</param>
/// <param name="scopes">Creates scopes to ask the server of the master for its identity.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class StorageClaim(BlobStores stores, MasterDatabase master, IServiceScopeFactory scopes, TimeProvider timeProvider)
{
    /// <summary>
    /// The object, beside the files of the platform and of the organizations.
    /// </summary>
    internal const string MarkerObject = "cabinet.json";

    /// <summary>
    /// How often a running process renews the mark.
    /// </summary>
    internal static readonly TimeSpan Renewal = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long a mark counts after it was renewed: a few renewals may fail.
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How far the clocks of a server of the application and of its database may be apart, and how long a server that stops may
    /// still renew the mark.
    /// </summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The JSON of the mark.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Refuses a restore while a cabinet at work holds the storage.
    /// </summary>
    /// <param name="ownIsAllowed">Whether this very installation may be at work: an organization is restored while the
    /// others work; the platform is not.</param>
    /// <param name="take">Whether the operator says that nobody uses the storage: the mark is deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When it does; the message says what to do.</exception>
    public async Task EnsureFreeAsync(bool ownIsAllowed, bool take, CancellationToken cancellationToken)
    {
        if (stores.Objects is not { } objects || await FindAsync(objects, cancellationToken) is not { } mark || !IsFresh(mark))
        {
            return;
        }

        if (take)
        {
            // One a running cabinet writes again in a moment, so the next command is refused once more.
            await objects.RemoveAsync(MarkerObject, cancellationToken);
            return;
        }

        if (ownIsAllowed && IsOf(mark, await IdentifyAsync(cancellationToken)))
        {
            return;
        }

        throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"A cabinet works with the files of {objects.AddressOf(string.Empty)}: it said so at {mark.RenewedAt.UtcDateTime:u} ({MarkerObject}), and the restore would replace them. Nothing was done. For a trial restore set another Storage:S3:Bucket or Storage:S3:Prefix. If this is the cabinet to restore, stop all its servers and run the command again {Lifetime.TotalMinutes:0} minutes later, or add --take-storage when you are sure that no server uses this storage."));
    }

    /// <summary>
    /// Renews the mark of this installation.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when another installation renewed its own a moment ago: that one stays.</returns>
    internal async Task<bool> RenewAsync(CancellationToken cancellationToken)
    {
        if (stores.Objects is not { } objects)
        {
            return true;
        }

        var own = await IdentifyAsync(cancellationToken);
        if (await FindAsync(objects, cancellationToken) is { } mark && IsFresh(mark) && !IsOf(mark, own))
        {
            return false;
        }

        var renewed = JsonSerializer.SerializeToUtf8Bytes(own with { RenewedAt = timeProvider.GetUtcNow() }, Json);
        await objects.WriteAsync(MarkerObject, replace: true, async (target, token) => await target.WriteAsync(renewed, token), cancellationToken);
        return true;
    }

    /// <summary>
    /// Reads the mark; one nobody can read counts as somebody's from the moment it was written.
    /// </summary>
    /// <param name="objects">The storage.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mark, or <see langword="null"/> without one.</returns>
    private static async Task<Mark?> FindAsync(S3BlobStore objects, CancellationToken cancellationToken)
    {
        if (await objects.FindAsync(MarkerObject, cancellationToken) is not { } found)
        {
            return null;
        }

        await using var content = await objects.OpenReadAsync(MarkerObject, cancellationToken);
        if (content is null)
        {
            return null;
        }

        try
        {
            if (await JsonSerializer.DeserializeAsync<Mark>(content, Json, cancellationToken) is { Installation: not null } mark)
            {
                return mark;
            }
        }
        catch (JsonException)
        {
            // Cut or of another program: as below.
        }

        return new Mark(string.Empty, found.ModifiedAt);
    }

    /// <summary>
    /// Whether a mark is this installation's. A copy of the machine — a snapshot, a base backup of the database — has the same
    /// identifier and the same name of the master, but a database server that started at another moment: a mark that names
    /// another start and was renewed since this server started is somebody's who works beside it (review R5-F01). After a
    /// restart of the own server the mark names the former start, but nobody renewed it since; and one of a server this one
    /// took over from is out of date in ten minutes.
    /// </summary>
    /// <param name="mark">The mark.</param>
    /// <param name="own">What this installation would write.</param>
    /// <returns>The result.</returns>
    private static bool IsOf(Mark mark, Mark own)
        => string.Equals(mark.Installation, own.Installation, StringComparison.Ordinal)
            && (mark.ServerStartedAt is not { } started || started == own.ServerStartedAt || mark.RenewedAt <= own.ServerStartedAt + Tolerance);

    /// <summary>
    /// Whether a mark still counts (one of a clock that is ahead does).
    /// </summary>
    /// <param name="mark">The mark.</param>
    /// <returns>The result.</returns>
    private bool IsFresh(Mark mark) => timeProvider.GetUtcNow() - mark.RenewedAt < Lifetime;

    /// <summary>
    /// The identity of this installation: its PostgreSQL server, which has an identifier of its own from its creation, and
    /// the name of the master there. A trial cabinet with the same settings has another server; nothing is kept for it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mark it would write (of the identity a digest: the storage is somebody else's machine).</returns>
    private async Task<Mark> IdentifyAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database;
        var server = await database
            .SqlQueryRaw<string>("SELECT system_identifier::text AS \"Value\" FROM pg_control_system()")
            .SingleAsync(cancellationToken);
        var started = await database.SqlQueryRaw<DateTimeOffset>("SELECT pg_postmaster_start_time() AS \"Value\"").SingleAsync(cancellationToken);
        return new Mark(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{server}/{master.DatabaseName}"))), timeProvider.GetUtcNow(), started);
    }

    /// <summary>
    /// What the object holds.
    /// </summary>
    /// <param name="Installation">The installation.</param>
    /// <param name="RenewedAt">When it said last that it works.</param>
    /// <param name="ServerStartedAt">When its database server started; nothing in a mark of an earlier version.</param>
    private sealed record Mark(string Installation, DateTimeOffset RenewedAt, DateTimeOffset? ServerStartedAt = null);
}
