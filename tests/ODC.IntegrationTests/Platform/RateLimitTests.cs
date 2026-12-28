using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Options;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Options;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Options;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The rate limits answer 429 where guessing or harvesting would start: the account forms per client address (every
/// attempt names another account, so only that limit can stop them), the people pickers per person, and what one person
/// writes to many (comments, requests: audit RATE-05; group chats: review R4-C04); a limit of one client or person leaves the others alone.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class RateLimitTests(OdcApplication app)
{
    /// <summary>
    /// Gets the configured general limits.
    /// </summary>
    private RateLimitOptions Limits => LimitsOf<RateLimitOptions>();

    [Fact]
    public async Task One_address_gets_a_limited_number_of_sign_in_attempts_a_minute()
    {
        using var client = app.CreateApiClient();
        await client.RefreshContextAsync();

        // A few at once: every attempt hashes a password, and one after another they may take longer than the minute.
        var statuses = new List<HttpStatusCode>();
        foreach (var attempts in Enumerable.Range(0, Limits.AnonymousAccount).Chunk(4))
        {
            statuses.AddRange(await Task.WhenAll(attempts.Select(async attempt =>
            {
                using var response = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto($"sweep{attempt}@odc.local", "Not-The-Password-1", RememberMe: false));
                return response.StatusCode;
            })));
        }

        Assert.All(statuses, static s => Assert.Equal(HttpStatusCode.BadRequest, s));
        using var refused = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto("sweep.last@odc.local", "Not-The-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(refused));
        Assert.InRange(refused.Headers.RetryAfter?.Delta ?? default, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));

        // Another address is not affected.
        using var other = app.CreateApiClient();
        await other.RefreshContextAsync();
        using var allowed = await other.PostAsync("/api/v1/auth/login", new LoginRequestDto("sweep@odc.local", "Not-The-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
    }

    [Fact]
    public async Task Walking_the_people_picker_is_cut_off_for_that_person_only()
    {
        using var walker = await app.Accounts.SignInAsync(Demo.HeadOfFinance);
        HttpStatusCode last = default;
        for (var attempt = 0; attempt <= Limits.PeopleSearch; attempt++)
        {
            using var response = await walker.GetAsync($"/api/v1/chats/people?term=a{attempt}");
            last = response.StatusCode;
            if (attempt < Limits.PeopleSearch)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);

        using var colleague = await app.Accounts.SignInAsync(Demo.Director);
        using var allowed = await colleague.GetAsync("/api/v1/chats/people?term=a");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task One_person_writes_a_limited_number_of_comments_a_minute()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var writer = await app.Accounts.SignInAsync(Demo.HeadOfFinance);
        var article = await admin.PostAsync<CreatedIdDto>("/api/v1/news", new NewsRequestDto("Обговорення без повені", "Анонс", "<p>Текст</p>", "feature", false, true, false, true));

        await LimitedAsync(LimitsOf<DiscussionRateLimitOptions>().NewsComments, () => writer.PostAsync($"/api/v1/news/{article.Id}/comments", new CommentRequestDto("Ще один")));

        using var allowed = await admin.PostAsync($"/api/v1/news/{article.Id}/comments", new CommentRequestDto("Інша людина"));
        Assert.True(allowed.IsSuccessStatusCode);
        using var reading = await writer.GetAsync($"/api/v1/news/{article.Id}/discussion");
        Assert.Equal(HttpStatusCode.OK, reading.StatusCode);
    }

    [Fact]
    public async Task One_person_submits_a_limited_number_of_requests_an_hour()
    {
        using var author = await app.Accounts.SignInAsync(Demo.HeadOfFinance);

        await LimitedAsync(LimitsOf<TicketRateLimitOptions>().Tickets, () => author.SendFormAsync(HttpMethod.Post, "/api/v1/tickets", [
            ("Category", nameof(TicketCategory.Question)),
            ("Priority", nameof(TicketPriority.Low)),
            ("Subject", "Питання"),
            ("Description", "Опис"),
        ]));
    }

    [Fact]
    public async Task One_person_creates_a_limited_number_of_group_chats_an_hour()
    {
        using var creator = await app.Accounts.SignInAsync(Demo.HeadOfFinance);
        using var colleague = await app.Accounts.SignInAsync(Demo.Director);

        await LimitedAsync(LimitsOf<ChatRateLimitOptions>().ChatGroups, () => creator.PostAsync("/api/v1/chats", new CreateGroupChatRequestDto("Група", [colleague.Context!.User!.Id])));

        using var allowed = await colleague.PostAsync("/api/v1/chats", new CreateGroupChatRequestDto("Інша людина", [creator.Context!.User!.Id]));
        Assert.True(allowed.IsSuccessStatusCode);
    }

    /// <summary>
    /// Repeats a request until its limit: every one within it succeeds, the next answers 429.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <param name="send">Sends the request.</param>
    /// <returns>A task.</returns>
    private static async Task LimitedAsync(int limit, Func<Task<HttpResponseMessage>> send)
    {
        for (var attempt = 0; attempt < limit; attempt++)
        {
            using var response = await send();
            Assert.True(response.IsSuccessStatusCode, $"attempt {attempt + 1}: {(int)response.StatusCode}");
        }

        using var refused = await send();
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(refused));
    }

    /// <summary>
    /// The configured limits of a feature.
    /// </summary>
    /// <typeparam name="TOptions">The options of the feature.</typeparam>
    /// <returns>The limits.</returns>
    private TOptions LimitsOf<TOptions>()
        where TOptions : class
        => app.Services.GetRequiredService<IOptions<TOptions>>().Value;
}
