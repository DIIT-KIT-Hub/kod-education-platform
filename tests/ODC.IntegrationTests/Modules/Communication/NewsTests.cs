using System.Net;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Communication;

/// <summary>
/// The cabinet's own news: written by whoever holds <c>news.manage</c>, the same for the people of every organization,
/// with replies told where their recipients work and forgotten everywhere with the article.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class NewsTests(OdcApplication app)
{
    [Fact]
    public async Task Everyone_reads_the_same_news_in_every_organization_and_only_their_editors_write_them()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        using var admin = await app.Accounts.AdminAsync();
        var id = await PublishAsync(admin, "Оновлення кабінету для всіх");

        foreach (var (client, path) in new[] { (engineer, "/api/v1/news"), (engineer, "/o/FUND/api/v1/news"), (fundHead, "/api/v1/news"), (fundHead, "/o/ORG/api/v1/news") })
        {
            Assert.Contains((await client.GetAsync<PagedResult<NewsListItemDto>>($"{path}?PageSize=100")).Items, a => a.Id == id);
        }

        using var written = await fundHead.PostAsync("/api/v1/news", Article("Новина фонду"));
        Assert.Equal(HttpStatusCode.Forbidden, written.StatusCode);
        using var deleted = await engineer.DeleteAsync($"/api/v1/news/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, deleted.StatusCode);
    }

    [Fact]
    public async Task A_reply_is_told_where_its_recipient_works_and_goes_with_the_article_in_every_organization()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        using var admin = await app.Accounts.AdminAsync();
        var id = await PublishAsync(admin, "Новина з обговоренням");
        foreach (var client in new[] { engineer, fundHead })
        {
            var comment = await client.PostAsync<CreatedIdDto>($"/api/v1/news/{id}/comments", new CommentRequestDto("Питання"));
            await admin.PostAsync<CreatedIdDto>($"/api/v1/news/{id}/comments", new CommentRequestDto("Відповідь", comment.Id));
        }

        await Eventually.UntilAsync(async () => await ToldAsync(engineer, id) == "ORG" && await ToldAsync(fundHead, id) == "FUND", TimeSpan.FromSeconds(30), "both authors are told of the reply in their own organizations");

        using var deleted = await admin.DeleteAsync($"/api/v1/news/{id}");
        await ApiClient.ExpectAsync(deleted, HttpStatusCode.NoContent, HttpStatusCode.OK);
        await Eventually.UntilAsync(async () => await ToldAsync(engineer, id) is null && await ToldAsync(fundHead, id) is null, TimeSpan.FromSeconds(30), "the notifications go with the article in both organizations");
    }

    [Fact]
    public async Task A_news_image_is_seen_only_by_its_uploader_until_a_published_article_shows_it()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        using var uploaded = await admin.SendFormAsync(HttpMethod.Post, "/api/v1/media", [], new UploadedFile("file", "photo.png", TestFiles.Png(), "image/png"));
        var image = await ApiClient.ReadAsync<MediaDto>(uploaded);

        using var own = await admin.GetAsync(image.Url);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.True(own.Headers.CacheControl is { Private: true, NoCache: true }, own.Headers.CacheControl?.ToString());
        using var other = await fundHead.GetAsync(image.Url);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        using var thumbnail = await fundHead.GetAsync(image.ThumbnailUrl);
        Assert.Equal(HttpStatusCode.NotFound, thumbnail.StatusCode);

        await admin.PostAsync<CreatedIdDto>("/api/v1/news", Article("Новина із зображенням") with { Body = $"<p>Текст</p><p><img src=\"{image.Url}\"></p>" });
        using var shown = await fundHead.GetAsync(image.Url);
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.True(shown.Headers.CacheControl is { NoCache: false, MaxAge.Days: 365 }, shown.Headers.CacheControl?.ToString());
    }

    /// <summary>
    /// A published article.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The request.</returns>
    private static NewsRequestDto Article(string title) => new(title, title, $"<p>{title}</p>", "feature", false, true, false, true);

    /// <summary>
    /// Publishes an article.
    /// </summary>
    /// <param name="editor">Who writes it.</param>
    /// <param name="title">The title.</param>
    /// <returns>Its identifier.</returns>
    private static async Task<Guid> PublishAsync(ApiClient editor, string title) => (await editor.PostAsync<CreatedIdDto>("/api/v1/news", Article(title))).Id;

    /// <summary>
    /// The organization that holds a person's notification of a reply under an article.
    /// </summary>
    /// <param name="client">The person's browser.</param>
    /// <param name="articleId">The article.</param>
    /// <returns>The organization's code, or null when they have none.</returns>
    private static async Task<string?> ToldAsync(ApiClient client, Guid articleId)
        => (await client.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?PageSize=100")).Items.FirstOrDefault(n => n.EntityId == articleId && n.Kind == NotificationKind.NewsReply)?.OrganizationCode;
}
