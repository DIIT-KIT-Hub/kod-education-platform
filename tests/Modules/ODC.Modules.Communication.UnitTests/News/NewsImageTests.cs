using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Services;
using ODC.Modules.Communication.UnitTests.Support;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// The images of the news editor: uploaded by news editors, processed before they are stored.
/// </summary>
public sealed class NewsImageTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="NewsImageTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public NewsImageTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_news_editor_uploads_an_image_and_gets_its_addresses()
    {
        var media = (await As(_world.StewardA).SendAsync(new UploadNewsImageCommand(Image()))).Ok();

        Assert.Equal($"/media/{media.Id:N}", media.Url);
        Assert.Equal($"/media/{media.Id:N}/thumb", media.ThumbnailUrl);
        Assert.Contains(media.Id, _world.Storage.Stored);
        Assert.Contains(_world.Master.MediaFiles, m => m.Id == media.Id);
    }

    [Fact]
    public async Task A_file_the_image_processor_cannot_read_is_not_stored()
    {
        var result = await As(_world.StewardA).SendAsync(new UploadNewsImageCommand(new FileUpload(new MemoryStream([0, 2, 3]), "photo.png", "image/png", 3)));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(_world.Storage.Stored);
    }

    [Fact]
    public async Task An_image_the_server_cannot_process_in_time_is_busy_or_too_complex_and_not_stored()
    {
        var busy = await As(_world.StewardA).SendAsync(new UploadNewsImageCommand(new FileUpload(new MemoryStream([0xBB, 2, 3]), "photo.png", "image/png", 3)));
        var slow = await As(_world.StewardA).SendAsync(new UploadNewsImageCommand(new FileUpload(new MemoryStream([0xCC, 2, 3]), "photo.png", "image/png", 3)));

        Assert.Equal(("image_busy", ErrorType.Unavailable), (busy.Error?.Code, busy.Failure()));
        Assert.Equal(("image_too_complex", ErrorType.Validation), (slow.Error?.Code, slow.Failure()));
        Assert.Empty(_world.Storage.Stored);
    }

    [Fact]
    public async Task An_image_is_handed_to_the_processor_as_it_came()
    {
        // Review R4-C01: the media library (news, covers, profile photos) read the whole image before its turn.
        var images = new RecordingImageProcessor(static () => throw new ImageProcessingException("The image queue is full.") { Busy = true });
        var upload = Image();

        var refused = await _world.As(_world.StewardA, services => services.AddSingleton<IImageProcessor>(images)).SendAsync(new UploadNewsImageCommand(upload));

        Assert.Equal("image_busy", refused.Error?.Code);
        Assert.Equal((upload.Content, 0L, upload.Length), Assert.Single(images.Received));
        Assert.Equal(0, upload.Content.Position);
    }

    [Fact]
    public async Task Only_news_editors_upload_images()
    {
        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new UploadNewsImageCommand(Image()))).Failure());
    }

    [Fact]
    public async Task An_image_of_a_draft_is_its_editors_and_of_a_published_article_everyones()
    {
        var command = new SaveNewsCommand("Фото", "Анонс", "<p>Текст</p>", "feature", IsPinned: false, Publish: false, null, RemoveCover: false);
        var steward = As(_world.StewardA);
        var id = (await steward.SendAsync(new CreateNewsArticleCommand(command))).Ok();
        var token = TestContext.Current.CancellationToken;

        Assert.True(await steward.Get<INewsImageAccess>().CanSeeAsync(id, token));
        Assert.False(await As(_world.EmployeeB).Get<INewsImageAccess>().CanSeeAsync(id, token));

        Assert.True((await steward.SendAsync(new UpdateNewsArticleCommand(id, command with { Publish = true }))).IsSuccess);
        Assert.True(await As(_world.EmployeeB).Get<INewsImageAccess>().CanSeeAsync(id, token));
        Assert.False(await steward.Get<INewsImageAccess>().CanSeeAsync(Guid.NewGuid(), token));
    }

    /// <summary>
    /// A small PNG file.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Image() => new(new MemoryStream([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]), "photo.png", "image/png", 7);

    /// <summary>
    /// The services of a user with the recorded audit.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, _audit.Register);
}
