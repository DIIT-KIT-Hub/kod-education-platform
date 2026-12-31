using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// The disk space of the chats (audit RATE-01): forwarded messages share the stored files, a file goes with the last
/// message that names it, and the quotas and the reserve of the disk refuse what does not fit.
/// </summary>
public sealed class ChatFileTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatFileTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public ChatFileTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Forwarding_stores_nothing_and_a_file_goes_with_the_last_message_that_names_it()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var original = (await a.SendAsync(chat, Message(Pdf(1_000)), Token)).Ok();

        var copies = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            copies.Add(Assert.Single((await a.ForwardAsync(chat, chat, [original.Id], Token)).Ok()).Id);
        }

        Assert.Single(_world.Files.Stored);

        // The original goes: every copy still opens.
        Assert.True((await a.DeleteAsync(chat, original.Id, Token)).IsSuccess);
        Assert.Single(_world.Files.Stored);
        var last = copies[^1];
        var kept = await _world.Db.ChatAttachments.AsNoTracking().Where(f => f.MessageId == last).Select(static f => f.Id).SingleAsync(Token);
        Assert.True((await a.OpenAttachmentAsync(chat, kept, thumbnail: false, Token)).IsSuccess);

        foreach (var copy in copies.SkipLast(1))
        {
            Assert.True((await a.DeleteAsync(chat, copy, Token)).IsSuccess);
        }

        Assert.Single(_world.Files.Stored);
        Assert.True((await a.DeleteAsync(chat, copies[^1], Token)).IsSuccess);
        Assert.Empty(_world.Files.Stored);
    }

    [Fact]
    public async Task A_deleted_chat_keeps_the_files_forwarded_out_of_it()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var source = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var target = (await a.OpenDirectAsync(_world.EmployeeS.Id, Token)).Ok();
        var original = (await a.SendAsync(source, Message(Pdf(1_000), Pdf(2_000)), Token)).Ok();
        var alone = (await a.SendAsync(source, Message(Pdf(3_000)), Token)).Ok();
        Assert.Single((await a.ForwardAsync(target, source, [original.Id], Token)).Ok());
        Assert.Equal(3, _world.Files.Stored.Count);

        Assert.True((await a.DeleteChatAsync(source, Token)).IsSuccess);

        Assert.Equal(2, _world.Files.Stored.Count);
        Assert.Single(alone.Attachments);
        Assert.True((await a.DeleteChatAsync(target, Token)).IsSuccess);
        Assert.Empty(_world.Files.Stored);
    }

    [Fact]
    public async Task Messages_whose_files_exceed_one_message_are_not_forwarded_together()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var messages = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            messages.Add((await a.SendAsync(chat, Message(Pdf(1_000)), Token)).Ok().Id);
        }

        // Rows that say 20 MB each, so the test moves no 60 MB.
        await _world.Db.ChatAttachments.ExecuteUpdateAsync(static s => s.SetProperty(static f => f.Size, 20L * 1024 * 1024), Token);
        _world.Db.ChangeTracker.Clear();
        var count = await _world.Db.ChatMessages.CountAsync(Token);

        Assert.Equal(ErrorType.Validation, (await a.ForwardAsync(chat, chat, messages, Token)).Failure());

        Assert.Equal(count, await _world.Db.ChatMessages.CountAsync(Token));
        Assert.Equal(3, _world.Files.Stored.Count);
        Assert.Equal(2, (await a.ForwardAsync(chat, chat, [.. messages.Take(2)], Token)).Ok().Count);
    }

    [Fact]
    public async Task A_person_fills_only_their_share_of_the_chats_and_gets_it_back_by_deleting()
    {
        var quotas = Quotas(person: 1, organization: 100);
        var a = _world.As(_world.EmployeeA, quotas).Chats;
        var b = _world.As(_world.EmployeeB, quotas).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var first = (await a.SendAsync(chat, Message(Pdf(700_000)), Token)).Ok();

        var refused = await a.SendAsync(chat, Message(Pdf(700_000)), Token);

        Assert.Equal((ErrorType.Conflict, StorageQuota.ErrorCode), (refused.Failure(), refused.Error?.Code));
        Assert.Single(_world.Files.Stored);
        Assert.Empty(await _world.Db.Set<StorageReservation>().AsNoTracking().ToListAsync(Token));

        // Text goes on, the other person has a share of their own, and the space of a deleted message is free again.
        Assert.True((await a.SendAsync(chat, Message(), Token)).IsSuccess);
        Assert.True((await b.SendAsync(chat, Message(Pdf(700_000)), Token)).IsSuccess);
        Assert.True((await a.DeleteAsync(chat, first.Id, Token)).IsSuccess);
        Assert.True((await a.SendAsync(chat, Message(Pdf(700_000)), Token)).IsSuccess);
    }

    [Fact]
    public async Task A_forwarded_file_counts_in_the_share_of_whoever_forwards_it_but_once_for_the_organization()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var messages = new[]
        {
            (await a.SendAsync(chat, Message(Pdf(600_000)), Token)).Ok().Id,
            (await a.SendAsync(chat, Message(Pdf(300_000)), Token)).Ok().Id,
        };

        // The organization is nearly full, but forwarding stores nothing: both go.
        var b = _world.As(_world.EmployeeB, Quotas(person: 1, organization: 1)).Chats;
        Assert.Equal(2, (await b.ForwardAsync(chat, chat, messages, Token)).Ok().Count);

        // A new file does not fit any more, for either of them.
        var refused = await b.SendAsync(chat, Message(Pdf(200_000)), Token);
        Assert.Equal(StorageQuota.ErrorCode, refused.Error?.Code);
        var everyone = await _world.As(_world.EmployeeS, Quotas(person: 1, organization: 1)).Chats.OpenDirectAsync(_world.EmployeeA.Id, Token);
        Assert.Equal(StorageQuota.ErrorCode, (await _world.As(_world.EmployeeS, Quotas(person: 1, organization: 1)).Chats.SendAsync(everyone.Ok(), Message(Pdf(200_000)), Token)).Error?.Code);
    }

    [Fact]
    public async Task A_platform_administrator_is_never_refused_by_a_quota()
    {
        var admin = _world.As(_world.Admin, Quotas(person: 1, organization: 1)).Chats;
        var chat = (await admin.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();

        for (var i = 0; i < 3; i++)
        {
            Assert.True((await admin.SendAsync(chat, Message(Pdf(700_000)), Token)).IsSuccess);
        }
    }

    [Fact]
    public async Task A_disk_almost_full_takes_text_but_no_attachments()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        _world.Space.IsLow = true;

        var refused = await a.SendAsync(chat, Message(Pdf(1_000)), Token);

        Assert.Equal((ErrorType.Unavailable, "storage_low"), (refused.Failure(), refused.Error?.Code));
        Assert.Empty(_world.Files.Stored);
        Assert.True((await a.SendAsync(chat, Message(), Token)).IsSuccess);
    }

    [Fact]
    public async Task A_lost_answer_to_the_commit_keeps_the_files_of_the_message()
    {
        // Review round 15 (R5-F02): the message found its own first save as a twin and deleted the only files.
        var chat = (await _world.As(_world.EmployeeA).Chats.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var lost = new LostCommits(chooses: static db => db.ChangeTracker.Entries<ChatMessage>().Any(static e => e.State == EntityState.Added));
        await using var db = new OrganizationDbContext(lost.Retrying((DbContextOptions<OrganizationDbContext>)_world.Db.GetService<IDbContextOptions>()));
        var sender = _world.As(_world.EmployeeA, services => services.AddSingleton(db)).Chats;

        var sent = (await sender.SendAsync(chat, Message(Pdf(1_000)), Token)).Ok();

        Assert.Equal(1, lost.Count);
        Assert.Single(sent.Attachments);
        Assert.Single(_world.Files.Stored);
    }

    /// <summary>
    /// Quotas of the chats in megabytes.
    /// </summary>
    /// <param name="person">Of one person.</param>
    /// <param name="organization">Of the organization.</param>
    /// <returns>What replaces the settings.</returns>
    private static Action<IServiceCollection> Quotas(int person, int organization) => services => services.AddSingleton(
        Options.Create(new StorageQuotaOptions { ChatsPersonMegabytes = person, ChatsOrganizationMegabytes = organization }));

    /// <summary>
    /// Builds a message with a new client identifier.
    /// </summary>
    /// <param name="files">The attachments.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Message(params FileUpload[] files) => new(Guid.NewGuid(), "<p>Текст</p>", files);

    /// <summary>
    /// Builds a PDF of a size (only its first bytes are read).
    /// </summary>
    /// <param name="size">The bytes.</param>
    /// <returns>The upload.</returns>
    private static FileUpload Pdf(int size)
    {
        var content = new byte[size];
        "%PDF-1.4 "u8.CopyTo(content);
        return new FileUpload(new MemoryStream(content), "звіт.pdf", "application/pdf", size);
    }
}
