using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// The rule that somebody can always administer the platform (audit findings TEN-03 and TEN-04): at least one account that
/// can sign in — not blocked, with a password — holds <c>administration.all</c> in an active organization, by a role or
/// individually, minus the individual denials. Every change that could take the last one away holds this rule's lock
/// (<see cref="MasterLocks.PlatformAdministrators"/>, one for all servers) from before it reads what it changes until its
/// save is done, and asks <see cref="PlatformAdministratorsHold.CheckAsync"/> right before that save: the positions and
/// individual permissions of a person, an import, blocking an account, removing a password, the permissions of a role, the
/// suspension of an organization. So two administrators who take the rights from each other at the same moment never both
/// succeed. A change that is whole in itself, whatever was read before — an import: the positions after it, the accounts it
/// blocks — takes the lock only right before the check, and only when it touches somebody who holds the permission (review
/// R2-C03); one that works without it asks again as the last statement of its transaction (review R2-D05). What cannot take anybody away needs no lock: a new account, a resumed organization, the deletion of an
/// organization (only of a suspended one, whose people do not count) or of a role (only of one nobody holds).
/// <para>The lock is always taken last — after the lifecycle lock of an organization, never before one — so the two never
/// wait for each other. One request of this server at a time waits for it on a database session of its own, the others
/// wait in the memory, so a burst of edits takes one connection (<see cref="DatabaseOptions.LockConnectionsPerServer"/>).</para>
/// </summary>
/// <param name="scopes">Creates the scopes the rule is decided in.</param>
public sealed class PlatformAdministrators(IServiceScopeFactory scopes) : IDisposable
{
    /// <summary>
    /// The error code of a change that would leave nobody to administer the platform.
    /// </summary>
    public const string LastAdministratorCode = "last_administrator";

    /// <summary>
    /// The error code of a change that waited in vain for another one of the administrators' rights.
    /// </summary>
    public const string BusyCode = "administrators_busy";

    /// <summary>
    /// The turn of this server's requests.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>
    /// Gets or sets how long a change waits for another one before it answers 409 <see cref="BusyCode"/>.
    /// </summary>
    public TimeSpan RequestWait { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The error of a change that waited in vain.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => Error.Conflict(Texts.T("Зараз зберігається інша зміна прав користувачів. Спробуйте за хвилину."), BusyCode);

    /// <summary>
    /// Takes the rule's lock.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The hold (dispose it once the change is saved), or <see langword="null"/> when another change held the lock
    /// for the whole <see cref="RequestWait"/>.</returns>
    public Task<PlatformAdministratorsHold?> HoldAsync(CancellationToken cancellationToken) => HoldAsync(RequestWait, cancellationToken);

    /// <summary>
    /// Takes the rule's lock, waiting at most a while.
    /// </summary>
    /// <param name="wait">How long to wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The hold, or <see langword="null"/> when another change held the lock all the while.</returns>
    public async Task<PlatformAdministratorsHold?> HoldAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        if (!await _turn.WaitAsync(wait, cancellationToken))
        {
            return null;
        }

        MasterLock? taken = null;
        try
        {
            var left = wait - Stopwatch.GetElapsedTime(started);
            taken = await MasterLocks.TakeAsync(await ReadConnectionStringAsync(), MasterLocks.PlatformAdministrators, left > TimeSpan.Zero ? left : TimeSpan.Zero, cancellationToken);
            return taken is null ? null : new PlatformAdministratorsHold(scopes, taken, _turn);
        }
        finally
        {
            if (taken is null)
            {
                _turn.Release();
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _turn.Dispose();

    /// <summary>
    /// Reads the connection of the master database.
    /// </summary>
    /// <returns>The connection string.</returns>
    private async Task<string> ReadConnectionStringAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        return scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database.GetConnectionString()
            ?? throw new InvalidOperationException("The master database has no connection string.");
    }
}
