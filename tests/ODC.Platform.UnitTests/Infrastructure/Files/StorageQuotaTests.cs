using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The quotas of stored files under parallel uploads (audit RATE-01): the reservations count until their upload ends, so
/// no number of requests at once passes a quota together.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class StorageQuotaTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A megabyte.
    /// </summary>
    private const int Megabyte = 1024 * 1024;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parallel_uploads_never_pass_the_quota_together()
    {
        database.Reset();
        var person = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            await using var db = new OrganizationDbContext(database.OrganizationOptions);
            return await Quota(person).ReserveAsync(db, Kept(0), person, Megabyte * 3 / 10, Token);
        }));

        Assert.Equal(3, results.Count(static r => r.IsSuccess));
        Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal((ErrorType.Conflict, StorageQuota.ErrorCode), (r.Error!.Type, r.Error.Code)));
    }

    [Fact]
    public async Task A_reservation_ends_with_its_upload_or_after_an_hour_and_belongs_to_its_area()
    {
        database.Reset();
        var person = Guid.NewGuid();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
        await using var db = new OrganizationDbContext(database.OrganizationOptions);
        var quota = Quota(person, clock);

        var first = await quota.ReserveAsync(db, Kept(0), person, Megabyte, Token);
        Assert.False((await quota.ReserveAsync(db, Kept(0), person, 1, Token)).IsSuccess);
        Assert.True((await quota.ReserveAsync(db, Kept(0, StorageArea.Documents), person, Megabyte, Token)).IsSuccess);

        await first.Value!.DisposeAsync();
        Assert.True((await quota.ReserveAsync(db, Kept(0), person, Megabyte, Token)).IsSuccess);

        // An upload whose process died gives its space back by itself.
        clock.Advance(TimeSpan.FromHours(1));
        Assert.True((await quota.ReserveAsync(db, Kept(0), person, Megabyte, Token)).IsSuccess);

        // Only this area's: the documents' one waits for the next upload of a document.
        Assert.Single(await db.Set<StorageReservation>().AsNoTracking().Where(static r => r.Area == StorageArea.Chats).ToListAsync(Token));
    }

    [Fact]
    public async Task What_everybody_keeps_refuses_a_person_with_room_of_their_own()
    {
        database.Reset();
        var person = Guid.NewGuid();
        await using var db = new OrganizationDbContext(database.OrganizationOptions);
        var full = new StoredSizes(StorageArea.Chats, static (_, _) => Task.FromResult(0L), static _ => Task.FromResult(2L * Megabyte));

        Assert.Equal(StorageQuota.ErrorCode, (await Quota(person).ReserveAsync(db, full, person, 1, Token)).Error?.Code);
        Assert.True((await Quota(person).ReserveAsync(db, full, person, 0, Token)).IsSuccess);
        Assert.True((await Quota(person, permissions: [Permissions.Administration.AllOrganizations]).ReserveAsync(db, full, person, 50 * Megabyte, Token)).IsSuccess);
    }

    /// <summary>
    /// The quota of a person: a megabyte for them, two for everybody.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="clock">The clock (the system's by default).</param>
    /// <param name="permissions">What the person holds.</param>
    /// <returns>The quota.</returns>
    private static StorageQuota Quota(Guid person, TimeProvider? clock = null, params string[] permissions) => new(
        Options.Create(new StorageQuotaOptions { ChatsPersonMegabytes = 1, ChatsOrganizationMegabytes = 2, DocumentsPersonMegabytes = 1, DocumentsOrganizationMegabytes = 2 }),
        new Uploader(person, permissions),
        clock ?? TimeProvider.System);

    /// <summary>
    /// Files that add up to a size.
    /// </summary>
    /// <param name="size">The bytes of the person and of everybody.</param>
    /// <param name="area">The area.</param>
    /// <returns>The sizes.</returns>
    private static StoredSizes Kept(long size, StorageArea area = StorageArea.Chats) => new(area, (_, _) => Task.FromResult(size), _ => Task.FromResult(size));

    /// <summary>
    /// The person who uploads.
    /// </summary>
    /// <param name="id">The person.</param>
    /// <param name="permissions">What they hold.</param>
    private sealed class Uploader(Guid id, string[] permissions) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id => id;

        /// <inheritdoc />
        public string? DisplayName => null;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions => permissions.ToHashSet(StringComparer.Ordinal);

        /// <inheritdoc />
        public bool Has(string permission) => permissions.Contains(permission, StringComparer.Ordinal);
    }
}
