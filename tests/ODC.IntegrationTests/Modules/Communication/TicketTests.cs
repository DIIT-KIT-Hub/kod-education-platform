using System.Net;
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
    public async Task A_photo_of_a_request_stays_in_the_browsers_own_cache_and_in_no_shared_one()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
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
            Assert.True(served.Headers.CacheControl is { Private: true, Public: false, NoStore: false, MaxAge.Days: 365 }, served.Headers.CacheControl?.ToString());
        }
    }
}
