using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Communication.UnitTests.Attachments;

/// <summary>
/// What the platform's sweep is told of the attachments: a file any message or request names, the thumbnail of a photo
/// included, is never an orphan.
/// </summary>
public sealed class AttachmentReferenceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="AttachmentReferenceTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public AttachmentReferenceTests(PostgresDatabase database)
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
    public async Task The_files_of_a_chat_are_named_until_the_last_message_with_them_goes()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, Token)).Ok();
        var original = (await a.SendAsync(chat, new SendChatMessage(Guid.NewGuid(), "<p>Текст</p>", [Photo()]), Token)).Ok();
        Assert.True((await a.ForwardAsync(chat, chat, [original.Id], Token)).IsSuccess);
        Assert.True((await a.DeleteAsync(chat, original.Id, Token)).IsSuccess);

        await AssertNamedAsync(new ChatFileReferences(), _world.Db, ChatService.StorageCategory);
    }

    [Fact]
    public async Task The_files_of_a_request_are_named_in_the_master_database()
    {
        var request = new SubmitTicketCommand(TicketCategory.Bug, TicketPriority.High, "Не відкривається документ", "Опис", [Photo()]);
        Assert.True((await _world.As(_world.EmployeeA).SendAsync(request)).IsSuccess);

        await AssertNamedAsync(new TicketStoredFiles(), _world.Master, TicketService.StorageCategory);
    }

    /// <summary>
    /// A photo, stored with its thumbnail.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Photo()
    {
        byte[] content = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2];
        return new FileUpload(new MemoryStream(content), "фото.png", "image/png", content.Length);
    }

    /// <summary>
    /// Checks that both files of the photo are named and another one is not.
    /// </summary>
    /// <param name="references">What is asked.</param>
    /// <param name="db">The database of the rows.</param>
    /// <param name="category">The storage category.</param>
    /// <returns>A task.</returns>
    private async Task AssertNamedAsync(IStoredFileReferences references, DbContext db, string category)
    {
        var stored = _world.Files.Stored.Keys.Order(StringComparer.Ordinal).ToList();
        Assert.Equal(2, stored.Count);
        Assert.Equal([category], references.Categories);
        Assert.All(stored, key => Assert.StartsWith(category + "/", key, StringComparison.Ordinal));

        var named = await references.FindAsync(db, [.. stored, category + "/orphan"], Token);

        Assert.Equal(stored, named.Order(StringComparer.Ordinal));
    }
}
