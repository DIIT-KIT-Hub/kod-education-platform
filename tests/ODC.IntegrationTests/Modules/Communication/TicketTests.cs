using System.Net;
using System.Net.Http.Headers;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Queries.GetTicket;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Communication;

/// <summary>
/// Requests to the platform support through the API: the author, the handlers and everybody else.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class TicketTests(OdcApplication app)
{
    [Fact]
    public async Task Support_answers_a_request_and_only_the_author_and_support_see_it()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var admin = await app.Accounts.AdminAsync();
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);

        using var submitted = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/tickets",
            [
                ("Category", nameof(TicketCategory.Access)),
                ("Priority", nameof(TicketPriority.High)),
                ("Subject", "Немає доступу до архіву"),
                ("Description", "Після оновлення не відкривається архів документів."),
            ]);
        var id = (await ApiClient.ReadAsync<TicketIdResponseDto>(submitted)).Id;

        var all = await admin.GetAsync<PagedResult<TicketListItemDto>>("/api/v1/tickets?pageSize=100");
        Assert.Contains(all.Items, t => t.Id == id && t.Status == TicketStatus.New);
        using var answered = await admin.SendFormAsync(HttpMethod.Post, $"/api/v1/tickets/{id}/messages", [("Body", "Доступ відновлено, перевірте, будь ласка.")]);
        await ApiClient.ExpectAsync(answered, HttpStatusCode.NoContent);

        var details = await engineer.GetAsync<TicketDetailsDto>($"/api/v1/tickets/{id}");
        Assert.Equal(TicketStatus.InProgress, details.Status);
        Assert.Contains(details.Messages, m => !m.FromAuthor && m.Body.Contains("Доступ відновлено", StringComparison.Ordinal));
        var mine = await engineer.GetAsync<PagedResult<TicketListItemDto>>("/api/v1/tickets/mine?pageSize=100");
        Assert.Contains(mine.Items, t => t.Id == id);

        using var foreign = await fundHead.GetAsync($"/api/v1/tickets/{id}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var list = await fundHead.GetAsync("/api/v1/tickets");
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task A_photo_of_a_request_is_asked_for_again_each_time_and_comes_only_when_it_changed()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        using var submitted = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/tickets",
            [
                ("Category", nameof(TicketCategory.Access)),
                ("Priority", nameof(TicketPriority.Normal)),
                ("Subject", "Знімок екрана"),
                ("Description", "Додаю знімок екрана."),
            ],
            new UploadedFile("files", "screen.png", TestFiles.Png(), "image/png"));
        var id = (await ApiClient.ReadAsync<TicketIdResponseDto>(submitted)).Id;

        var photo = Assert.Single((await engineer.GetAsync<TicketDetailsDto>($"/api/v1/tickets/{id}")).Messages.SelectMany(static m => m.Attachments));
        Assert.NotNull(photo.ThumbnailUrl);
        foreach (var address in new[] { photo.Url, photo.ThumbnailUrl })
        {
            using var served = await engineer.GetAsync(address);
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);
            Assert.Equal("image/avif", served.Content.Headers.ContentType?.MediaType);

            // Audit OBJ-08: a photo cached for a year outlived the right to see it on a shared computer.
            Assert.True(served.Headers.CacheControl is { Private: true, Public: false, NoCache: true, NoStore: false, MaxAge: null }, served.Headers.CacheControl?.ToString());
            var tag = Assert.IsType<EntityTagHeaderValue>(served.Headers.ETag);

            using var again = await AskAgainAsync(engineer, address, tag);
            Assert.Equal(HttpStatusCode.NotModified, again.StatusCode);
            using var stranger = await AskAgainAsync(fundHead, address, tag);
            Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
        }
    }

    /// <summary>
    /// Asks for a photo the browser already has.
    /// </summary>
    /// <param name="client">The person's browser.</param>
    /// <param name="address">The address.</param>
    /// <param name="tag">The entity tag of the photo it has.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> AskAgainAsync(ApiClient client, string address, EntityTagHeaderValue tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.IfNoneMatch.Add(tag);
        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
