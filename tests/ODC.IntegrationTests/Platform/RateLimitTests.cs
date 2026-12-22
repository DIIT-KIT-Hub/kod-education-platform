using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Platform.Security;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The rate limits answer 429 where guessing or harvesting would start: the account forms per client address (every
/// attempt names another account, so only that limit can stop them) and the people pickers per person; a limit of one
/// client or person leaves the others alone.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class RateLimitTests(OdcApplication app)
{
    /// <summary>
    /// Gets the configured limits.
    /// </summary>
    private RateLimitOptions Limits => app.Services.GetRequiredService<IOptions<RateLimitOptions>>().Value;

    [Fact]
    public async Task One_address_gets_a_limited_number_of_sign_in_attempts_a_minute()
    {
        using var client = app.CreateApiClient();
        await client.RefreshContextAsync();
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt <= Limits.AnonymousAccount; attempt++)
        {
            using var response = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto($"sweep{attempt}@odc.local", "Not-The-Password-1", RememberMe: false));
            statuses.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(response));
                Assert.InRange(response.Headers.RetryAfter?.Delta ?? default, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
            }
        }

        Assert.All(statuses.SkipLast(1), static s => Assert.Equal(HttpStatusCode.BadRequest, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);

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
}
